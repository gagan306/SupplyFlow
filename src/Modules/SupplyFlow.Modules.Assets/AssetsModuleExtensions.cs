using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Assets.Domain;
using SupplyFlow.Modules.Assets.Infrastructure;

namespace SupplyFlow.Modules.Assets;

public sealed class AssetOverviewReader(AssetDbContext db) : IAssetOverviewReader
{
    public async Task<AssetOverviewDto> GetOverviewAsync(
        long? organizationId,
        IReadOnlyList<long> allowedLocationIds,
        CancellationToken ct)
    {
        var query = db.Assets.AsNoTracking().AsQueryable();
        if (allowedLocationIds.Count > 0)
        {
            query = query.Where(a => allowedLocationIds.Contains(a.LocationId));
        }

        var statuses = await query.Select(a => a.Status).ToListAsync(ct);
        return new AssetOverviewDto(
            statuses.Count,
            statuses.Count(s => s == AssetStatus.Available),
            statuses.Count(s => s == AssetStatus.CheckedOut),
            statuses.Count(s => s == AssetStatus.InTransit),
            statuses.Count(s => s == AssetStatus.Maintenance));
    }
}

public static class AssetsModuleExtensions
{
    public static IServiceCollection AddAssetsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<AssetDbContext>(configuration, AssetDbContext.Schema);
        services.AddScoped<IAssetOverviewReader, AssetOverviewReader>();
        return services;
    }
}
