using Microsoft.EntityFrameworkCore;
using SupplyFlow.Modules.Loans.Infrastructure;
using Testcontainers.MsSql;

namespace SupplyFlow.IntegrationTests;

// Real SQL Server checks (concurrency, migrations, cross-tenant IDOR) need Docker and a
// multi-gigabyte SQL Server image. They are opt-in so normal CI stays fast and reliable:
// set SUPPLYFLOW_TESTCONTAINERS=1 on a Docker-capable machine to run them.
public class SqlServerContainerTests
{
    private static bool ContainerTestsEnabled() =>
        string.Equals(Environment.GetEnvironmentVariable("SUPPLYFLOW_TESTCONTAINERS"), "1", StringComparison.Ordinal) &&
        (File.Exists("/var/run/docker.sock") ||
         !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DOCKER_HOST")));

    [Fact]
    public async Task Module_Migrations_Apply_To_A_Real_Sql_Server()
    {
        if (!ContainerTestsEnabled())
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
