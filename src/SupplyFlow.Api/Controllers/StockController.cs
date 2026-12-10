using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Organization.Infrastructure;
using SupplyFlow.Modules.Stock.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/stock")]
[Authorize]
public sealed class StockController(
    StockDbContext stockDb,
    OrganizationDbContext orgDb,
    ITenantContext tenantContext) : ControllerBase
{
    [HttpGet("balances")]
    [RequirePermission(PermissionNames.StockRead)]
    public async Task<IActionResult> GetBalances(CancellationToken ct)
    {
        var allowedLocIds = await GetScopedLocationIdsAsync(ct);
        var query = stockDb.StockBalances.AsNoTracking().AsQueryable();
        if (allowedLocIds.Count > 0)
        {
            query = query.Where(b => allowedLocIds.Contains(b.LocationId));
        }

        var balances = await query
            .OrderBy(b => b.ItemId)
            .ThenBy(b => b.LocationId)
            .Select(b => new
            {
                b.Id,
                b.ItemId,
                b.LocationId,
                OnHandQty = b.Quantity,
                b.ReservedQty,
                AvailableQty = b.Quantity - b.ReservedQty,
                b.UpdatedAt
            })
            .ToListAsync(ct);

        return Ok(balances);
    }

    [HttpGet("movements")]
    [RequirePermission(PermissionNames.StockRead)]
    public async Task<IActionResult> GetMovements([FromQuery] int limit = 50, CancellationToken ct = default)
    {
        var allowedLocIds = await GetScopedLocationIdsAsync(ct);
        var query = stockDb.StockMovements.AsNoTracking().AsQueryable();
        if (allowedLocIds.Count > 0)
        {
            query = query.Where(m => allowedLocIds.Contains(m.LocationId));
        }

        var list = await query
            .OrderByDescending(m => m.CreatedAt)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(ct);

        return Ok(list);
    }

    [HttpGet("receipts")]
    [RequirePermission(PermissionNames.StockRead)]
    public async Task<IActionResult> GetReceipts(CancellationToken ct)
    {
        var allowedLocIds = await GetScopedLocationIdsAsync(ct);
        var query = stockDb.GoodsReceipts.AsNoTracking().AsQueryable();
        if (allowedLocIds.Count > 0)
        {
            query = query.Where(r => allowedLocIds.Contains(r.LocationId));
        }

        return Ok(await query.OrderByDescending(r => r.ReceivedAt).ToListAsync(ct));
    }

    private async Task<List<long>> GetScopedLocationIdsAsync(CancellationToken ct)
    {
        if (tenantContext.ScopedUnitIds.Count == 0) return [];
        return await orgDb.Locations.AsNoTracking()
            .Where(l => tenantContext.ScopedUnitIds.Contains(l.OrgUnitId))
            .Select(l => l.Id)
            .ToListAsync(ct);
    }
}
