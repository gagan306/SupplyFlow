using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SupplyFlow.BuildingBlocks.Infrastructure.Persistence;

public static class ModuleDbContextRegistrationExtensions
{
    public static IServiceCollection AddModuleDbContext<TContext>(
        this IServiceCollection services,
        IConfiguration configuration,
        string schemaName)
        where TContext : DbContext
    {
        services.AddDbContext<TContext>(options =>
            options.UseSupplyFlowDatabase(configuration, schemaName, typeof(TContext).Assembly));

        return services;
    }
}
