using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Catalog.Domain;
using SupplyFlow.Modules.Catalog.Infrastructure;

namespace SupplyFlow.Modules.Catalog;

public sealed class CatalogOverviewReader(CatalogDbContext db) : ICatalogOverviewReader
{
    public async Task<CatalogOverviewDto> GetOverviewAsync(long? organizationId, CancellationToken ct)
    {
        var items = db.Items.AsNoTracking().Where(x => x.IsActive);
        var total = await items.CountAsync(ct);
        var consumables = await items.CountAsync(x => x.ItemKind == ItemKind.Consumable, ct);
        var reusable = await items.CountAsync(x => x.ItemKind == ItemKind.Reusable, ct);
        var suppliers = await db.Suppliers.AsNoTracking().CountAsync(x => x.IsActive, ct);
        var categories = await db.Categories.AsNoTracking().CountAsync(ct);

        return new CatalogOverviewDto(total, consumables, reusable, suppliers, categories);
    }
}

public static class CatalogModuleExtensions
{
    public static IServiceCollection AddCatalogModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CatalogDbContext>(configuration, CatalogDbContext.Schema);
        services.AddScoped<ICatalogOverviewReader, CatalogOverviewReader>();
        return services;
    }
}
