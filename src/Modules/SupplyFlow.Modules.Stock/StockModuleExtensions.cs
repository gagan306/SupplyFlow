using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Stock.Infrastructure;

namespace SupplyFlow.Modules.Stock;

public sealed class StockOverviewReader(StockDbContext db) : IStockOverviewReader
{
    public async Task<StockOverviewDto> GetOverviewAsync(
        long? organizationId,
        IReadOnlyList<long> allowedLocationIds,
        CancellationToken ct)
    {
        var query = db.StockBalances.AsNoTracking().AsQueryable();
        if (allowedLocationIds.Count > 0)
        {
            query = query.Where(b => allowedLocationIds.Contains(b.LocationId));
        }

        var balances = await query.Select(b => new { b.Quantity, b.ReservedQty }).ToListAsync(ct);
        var onHand = balances.Sum(b => b.Quantity);
        var reserved = balances.Sum(b => b.ReservedQty);
        var available = onHand - reserved;
        var lowStock = balances.Count(b => (b.Quantity - b.ReservedQty) <= 15m);

        var movQuery = db.StockMovements.AsNoTracking().AsQueryable();
        if (allowedLocationIds.Count > 0)
        {
            movQuery = movQuery.Where(m => allowedLocationIds.Contains(m.LocationId));
        }
        var recentMovements = await movQuery.CountAsync(m => m.CreatedAt >= DateTime.UtcNow.AddDays(-7), ct);

        return new StockOverviewDto(onHand, reserved, available, lowStock, recentMovements);
    }
}

public static class StockModuleExtensions
{
    public static IServiceCollection AddStockModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<StockDbContext>(configuration, StockDbContext.Schema);
        services.AddScoped<IStockOverviewReader, StockOverviewReader>();
        return services;
    }
}
