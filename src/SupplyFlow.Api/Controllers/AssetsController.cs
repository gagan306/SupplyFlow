using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Assets.Infrastructure;
using SupplyFlow.Modules.Organization.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/assets")]
[Authorize]
public sealed class AssetsController(
    AssetDbContext assetDb,
    OrganizationDbContext orgDb,
    ITenantContext tenantContext) : ControllerBase
{
    [HttpGet]
    [RequirePermission(PermissionNames.AssetsRead)]
    public async Task<IActionResult> GetAssets(CancellationToken ct)
    {
        var allowedLocIds = tenantContext.ScopedUnitIds.Count == 0
            ? []
            : await orgDb.Locations.AsNoTracking()
                .Where(l => tenantContext.ScopedUnitIds.Contains(l.OrgUnitId))
                .Select(l => l.Id)
                .ToListAsync(ct);

        var query = assetDb.Assets.AsNoTracking().AsQueryable();
        if (allowedLocIds.Count > 0)
        {
            query = query.Where(a => allowedLocIds.Contains(a.LocationId));
        }

        return Ok(await query.OrderBy(a => a.AssetTag).ToListAsync(ct));
    }

    [HttpGet("{id:long}/maintenance")]
    [RequirePermission(PermissionNames.AssetsRead)]
    public async Task<IActionResult> GetMaintenance(long id, CancellationToken ct)
    {
        var logs = await assetDb.MaintenanceLogs.AsNoTracking()
            .Where(m => m.AssetId == id)
            .OrderByDescending(m => m.PerformedAt)
            .ToListAsync(ct);
        return Ok(logs);
    }
}
