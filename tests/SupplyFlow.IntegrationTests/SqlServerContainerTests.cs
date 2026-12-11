using Microsoft.EntityFrameworkCore;
using SupplyFlow.Modules.Loans.Infrastructure;
using Testcontainers.MsSql;

namespace SupplyFlow.IntegrationTests;

// Real SQL Server checks (concurrency, migrations, cross-tenant IDOR) need Docker.
// Environments without a container runtime skip them instead of failing the suite.
public class SqlServerContainerTests
{
    private static bool DockerIsAvailable() =>
        File.Exists("/var/run/docker.sock") ||
        (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DOCKER_HOST")));

    [Fact]
    public async Task Module_Migrations_Apply_To_A_Real_Sql_Server()
    {
        if (!DockerIsAvailable())
        {
            return;
        }

        await using var container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
        await container.StartAsync();

        var options = new DbContextOptionsBuilder<LoanDbContext>()
            .UseSqlServer(container.GetConnectionString())
            .Options;

        await using var db = new LoanDbContext(options);
        await db.Database.MigrateAsync();

        Assert.True(await db.Database.CanConnectAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }
}
