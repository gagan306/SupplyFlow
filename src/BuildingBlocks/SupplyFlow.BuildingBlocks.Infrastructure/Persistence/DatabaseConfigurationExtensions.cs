using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace SupplyFlow.BuildingBlocks.Infrastructure.Persistence;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    // "SqlServer" (default, used by Docker/production) or "Sqlite" (zero-setup local dev).
    public string Provider { get; set; } = "SqlServer";

    // SQLite uses one file per module schema, mirroring the one-schema-per-module design.
    public string SqliteDirectory { get; set; } = "App_Data";
}

public static class DatabaseConfigurationExtensions
{
    public static bool UsesSqlite(this IConfiguration configuration) =>
        string.Equals(
            configuration[$"{DatabaseOptions.SectionName}:Provider"],
            "Sqlite",
            StringComparison.OrdinalIgnoreCase);

    public static string GetSqliteConnectionString(this IConfiguration configuration, string schemaName)
    {
        var directory = configuration[$"{DatabaseOptions.SectionName}:SqliteDirectory"] ?? "App_Data";
        Directory.CreateDirectory(directory);
        return $"Data Source={Path.Combine(directory, $"supplyflow-{schemaName}.db")}";
    }

    public static DbContextOptionsBuilder UseSupplyFlowDatabase(
        this DbContextOptionsBuilder options,
        IConfiguration configuration,
        string schemaName,
        Assembly? migrationsAssembly = null)
    {
        if (configuration.UsesSqlite())
        {
            // Local development without Docker/SQL Server. Tables are created from the
            // model (EnsureCreated) because EF migrations target SQL Server.
            options.UseSqlite(configuration.GetSqliteConnectionString(schemaName));
            return options;
        }

        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

        options.UseSqlServer(connectionString, sql =>
        {
            sql.MigrationsHistoryTable($"__EFMigrationsHistory_{schemaName}", schemaName);
            if (migrationsAssembly is not null)
            {
                sql.MigrationsAssembly(migrationsAssembly.GetName().Name);
            }
        });

        return options;
    }
}
