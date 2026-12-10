using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Organization.Infrastructure;

namespace SupplyFlow.Modules.Organization;

public sealed class OrganizationOverviewReader(OrganizationDbContext db) : IOrganizationOverviewReader
{
    public async Task<OrganizationOverviewDto> GetOverviewAsync(
        long? organizationId,
        string? unitPathPrefix,
        CancellationToken ct)
    {
        var orgsCount = organizationId.HasValue
            ? await db.Organizations.AsNoTracking().CountAsync(x => x.Id == organizationId.Value, ct)
            : await db.Organizations.AsNoTracking().CountAsync(ct);

        var unitsQuery = db.OrgUnits.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(unitPathPrefix))
        {
            unitsQuery = unitsQuery.Where(u => u.Path.StartsWith(unitPathPrefix));
        }
        var unitIds = await unitsQuery.Select(u => u.Id).ToListAsync(ct);

        var locationsQuery = db.Locations.AsNoTracking()
            .Where(l => unitIds.Contains(l.OrgUnitId));

        var totalLocations = await locationsQuery.CountAsync(ct);
        var storeLocations = await locationsQuery.CountAsync(l => l.IsStore, ct);

        return new OrganizationOverviewDto(orgsCount, unitIds.Count, totalLocations, storeLocations);
    }
}

public static class OrganizationModuleExtensions
{
    public static IServiceCollection AddOrganizationModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<OrganizationDbContext>(configuration, OrganizationDbContext.Schema);
        services.AddScoped<IOrganizationOverviewReader, OrganizationOverviewReader>();
        return services;
    }
}
