using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Assets.Domain;
using SupplyFlow.Modules.Assets.Infrastructure;
using SupplyFlow.Modules.Audit;
using SupplyFlow.Modules.Catalog.Infrastructure;
using SupplyFlow.Modules.Loans.Domain;
using SupplyFlow.Modules.Loans.Infrastructure;
using SupplyFlow.Modules.Organization.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/assets")]
[Authorize]
public sealed class AssetsController(
    AssetDbContext assetDb,
    OrganizationDbContext orgDb,
    CatalogDbContext catalogDb,
    LoanDbContext loanDb,
    ITenantContext tenantContext,
    IAuditWriter auditWriter) : ControllerBase
{
    public sealed record CreateAssetRequest(
        long ItemId,
        string? AssetTag,
        string SerialNumber,
        long LocationId,
        AssetCondition Condition,
        DateOnly? PurchaseDate,
        decimal? PurchaseCost,
        DateOnly? WarrantyUntil);

    public sealed record UpdateAssetRequest(
        long LocationId,
        string SerialNumber,
        AssetCondition Condition,
        AssetStatus? Status,
        string? StatusReason,
        DateOnly? PurchaseDate,
        decimal? PurchaseCost,
        DateOnly? WarrantyUntil);

    public sealed record MaintenanceRequest(
        string MaintenanceType,
        string Description,
        decimal Cost,
        DateTime? PerformedAt,
        DateOnly? NextDueAt);

    // ------------------------------------------------------------------
    // Assets
    // ------------------------------------------------------------------

    [HttpGet]
    [RequirePermission(PermissionNames.AssetsRead)]
    public async Task<IActionResult> GetAssets([FromQuery] long? locationId, [FromQuery] string? status, CancellationToken ct = default)
    {
        var allowedLocIds = await GetScopedLocationIdsAsync(ct);

        var query = assetDb.Assets.AsNoTracking().AsQueryable();
        if (allowedLocIds.Count > 0)
        {
            query = query.Where(a => allowedLocIds.Contains(a.LocationId));
        }
        if (locationId.HasValue)
        {
            query = query.Where(a => a.LocationId == locationId.Value);
        }
        if (Enum.TryParse<AssetStatus>(status, true, out var parsedStatus))
        {
            query = query.Where(a => a.Status == parsedStatus);
        }

        return Ok(await query.OrderBy(a => a.AssetTag).ToListAsync(ct));
    }

    [HttpGet("{id:long}")]
    [RequirePermission(PermissionNames.AssetsRead)]
    public async Task<IActionResult> GetAsset(long id, CancellationToken ct)
    {
        var asset = await assetDb.Assets.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        if (asset is null)
        {
            return NotFound(new ProblemDetails { Title = "Asset not found.", Status = 404 });
        }
        if (!await IsLocationAllowedAsync(asset.LocationId, ct))
        {
            return Forbid();
        }
        return Ok(asset);
    }

    [HttpPost]
    [RequirePermission(PermissionNames.AssetsWrite)]
    public async Task<IActionResult> CreateAsset([FromBody] CreateAssetRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }
        if (!await catalogDb.Items.AnyAsync(i => i.Id == req.ItemId, ct))
        {
            return NotFound(new ProblemDetails { Title = "Catalog item not found.", Status = 404 });
        }
        if (!await orgDb.Locations.AnyAsync(l => l.Id == req.LocationId, ct))
        {
            return NotFound(new ProblemDetails { Title = "Location not found.", Status = 404 });
        }

        var tag = string.IsNullOrWhiteSpace(req.AssetTag)
            ? await GenerateAssetTagAsync(req.ItemId, ct)
            : req.AssetTag.Trim().ToUpperInvariant();

        if (await assetDb.Assets.AnyAsync(a => a.AssetTag == tag, ct))
        {
            return Conflict(new ProblemDetails { Title = "Asset tag already exists.", Status = 409 });
        }

        var asset = new Asset
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            ItemId = req.ItemId,
            AssetTag = tag,
            SerialNumber = req.SerialNumber.Trim(),
            LocationId = req.LocationId,
            Status = AssetStatus.Available,
            Condition = req.Condition,
            PurchaseDate = req.PurchaseDate,
            PurchaseCost = req.PurchaseCost,
            WarrantyUntil = req.WarrantyUntil,
            CreatedBy = tenantContext.UserEmail
        };
        assetDb.Assets.Add(asset);
        await assetDb.SaveChangesAsync(ct);

        assetDb.AssetStatusHistory.Add(new AssetStatusHistory
        {
            OrganizationId = asset.OrganizationId,
            AssetId = asset.Id,
            FromStatus = AssetStatus.Available,
            ToStatus = AssetStatus.Available,
            Reason = "Asset registered",
            ChangedBy = tenantContext.UserId ?? 0,
            ChangedAt = DateTime.UtcNow,
            CreatedBy = tenantContext.UserEmail
        });
        await assetDb.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(asset.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Asset.Created", "Asset", asset.Id.ToString(), $"Tag={asset.AssetTag}", ct: ct);
        return CreatedAtAction(nameof(GetAsset), new { id = asset.Id }, asset);
    }

    [HttpPut("{id:long}")]
    [RequirePermission(PermissionNames.AssetsWrite)]
    public async Task<IActionResult> UpdateAsset(long id, [FromBody] UpdateAssetRequest req, CancellationToken ct)
    {
        var asset = await assetDb.Assets.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (asset is null)
        {
            return NotFound(new ProblemDetails { Title = "Asset not found.", Status = 404 });
        }
        if (!await IsLocationAllowedAsync(asset.LocationId, ct))
        {
            return Forbid();
        }
        if (!await orgDb.Locations.AnyAsync(l => l.Id == req.LocationId, ct))
        {
            return NotFound(new ProblemDetails { Title = "Location not found.", Status = 404 });
        }

        var openLoan = await loanDb.Loans.AnyAsync(l => l.AssetId == id && (l.Status == LoanStatus.Open || l.Status == LoanStatus.Overdue), ct);

        if (req.Status.HasValue && req.Status.Value != asset.Status)
        {
            if (req.Status.Value == AssetStatus.CheckedOut)
            {
                return BadRequest(new ProblemDetails { Title = "Use the loan check-out endpoint to check out an asset.", Status = 400 });
            }
            if (openLoan)
            {
                return Conflict(new ProblemDetails { Title = "Return the open loan before changing this asset's status.", Status = 409 });
            }

            assetDb.AssetStatusHistory.Add(new AssetStatusHistory
            {
                OrganizationId = asset.OrganizationId,
                AssetId = asset.Id,
                FromStatus = asset.Status,
                ToStatus = req.Status.Value,
                Reason = string.IsNullOrWhiteSpace(req.StatusReason) ? "Manual status change" : req.StatusReason.Trim(),
                ChangedBy = tenantContext.UserId ?? 0,
                ChangedAt = DateTime.UtcNow,
                CreatedBy = tenantContext.UserEmail
            });
            asset.Status = req.Status.Value;
        }

        asset.LocationId = req.LocationId;
        asset.SerialNumber = req.SerialNumber.Trim();
        asset.Condition = req.Condition;
        asset.PurchaseDate = req.PurchaseDate;
        asset.PurchaseCost = req.PurchaseCost;
        asset.WarrantyUntil = req.WarrantyUntil;

        try
        {
            await assetDb.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails { Title = "The asset changed in another session. Reload and try again.", Status = 409 });
        }

        await auditWriter.WriteAsync(asset.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Asset.Updated", "Asset", asset.Id.ToString(), $"Tag={asset.AssetTag},Status={asset.Status},Condition={asset.Condition}", ct: ct);
        return Ok(asset);
    }

    [HttpDelete("{id:long}")]
    [RequirePermission(PermissionNames.AssetsWrite)]
    public async Task<IActionResult> DeleteAsset(long id, CancellationToken ct)
    {
        var asset = await assetDb.Assets.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (asset is null)
        {
            return NotFound(new ProblemDetails { Title = "Asset not found.", Status = 404 });
        }
        if (!await IsLocationAllowedAsync(asset.LocationId, ct))
        {
            return Forbid();
        }
        if (await loanDb.Loans.AnyAsync(l => l.AssetId == id && (l.Status == LoanStatus.Open || l.Status == LoanStatus.Overdue), ct))
        {
            return Conflict(new ProblemDetails { Title = "Return the open loan before deleting this asset.", Status = 409 });
        }

        asset.IsDeleted = true;
        await assetDb.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(asset.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Asset.Deleted", "Asset", asset.Id.ToString(), $"Tag={asset.AssetTag}", ct: ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Maintenance logs
    // ------------------------------------------------------------------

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

    [HttpPost("{id:long}/maintenance")]
    [RequirePermission(PermissionNames.AssetsWrite)]
    public async Task<IActionResult> CreateMaintenance(long id, [FromBody] MaintenanceRequest req, CancellationToken ct)
    {
        var asset = await assetDb.Assets.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (asset is null)
        {
            return NotFound(new ProblemDetails { Title = "Asset not found.", Status = 404 });
        }

        var log = new MaintenanceLog
        {
            OrganizationId = asset.OrganizationId,
            AssetId = id,
            MaintenanceType = req.MaintenanceType.Trim(),
            Description = req.Description.Trim(),
            Cost = req.Cost,
            PerformedAt = req.PerformedAt ?? DateTime.UtcNow,
            NextDueAt = req.NextDueAt,
            PerformedBy = tenantContext.UserId ?? 0,
            CreatedBy = tenantContext.UserEmail
        };
        assetDb.MaintenanceLogs.Add(log);

        if (asset.Status != AssetStatus.Maintenance && asset.Status != AssetStatus.CheckedOut)
        {
            assetDb.AssetStatusHistory.Add(new AssetStatusHistory
            {
                OrganizationId = asset.OrganizationId,
                AssetId = asset.Id,
                FromStatus = asset.Status,
                ToStatus = AssetStatus.Maintenance,
                Reason = $"Maintenance: {log.MaintenanceType}",
                ChangedBy = tenantContext.UserId ?? 0,
                ChangedAt = DateTime.UtcNow,
                CreatedBy = tenantContext.UserEmail
            });
            asset.Status = AssetStatus.Maintenance;
        }

        await assetDb.SaveChangesAsync(ct);
        return Ok(log);
    }

    [HttpPut("{id:long}/maintenance/{logId:long}")]
    [RequirePermission(PermissionNames.AssetsWrite)]
    public async Task<IActionResult> UpdateMaintenance(long id, long logId, [FromBody] MaintenanceRequest req, CancellationToken ct)
    {
        var log = await assetDb.MaintenanceLogs.FirstOrDefaultAsync(m => m.Id == logId && m.AssetId == id, ct);
        if (log is null)
        {
            return NotFound(new ProblemDetails { Title = "Maintenance log not found.", Status = 404 });
        }

        log.MaintenanceType = req.MaintenanceType.Trim();
        log.Description = req.Description.Trim();
        log.Cost = req.Cost;
        log.PerformedAt = req.PerformedAt ?? log.PerformedAt;
        log.NextDueAt = req.NextDueAt;
        await assetDb.SaveChangesAsync(ct);
        return Ok(log);
    }

    [HttpDelete("{id:long}/maintenance/{logId:long}")]
    [RequirePermission(PermissionNames.AssetsWrite)]
    public async Task<IActionResult> DeleteMaintenance(long id, long logId, CancellationToken ct)
    {
        var log = await assetDb.MaintenanceLogs.FirstOrDefaultAsync(m => m.Id == logId && m.AssetId == id, ct);
        if (log is null)
        {
            return NotFound(new ProblemDetails { Title = "Maintenance log not found.", Status = 404 });
        }

        log.IsDeleted = true;
        await assetDb.SaveChangesAsync(ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Status history
    // ------------------------------------------------------------------

    [HttpGet("{id:long}/history")]
    [RequirePermission(PermissionNames.AssetsRead)]
    public async Task<IActionResult> GetHistory(long id, CancellationToken ct)
    {
        var history = await assetDb.AssetStatusHistory.AsNoTracking()
            .Where(h => h.AssetId == id)
            .OrderByDescending(h => h.ChangedAt)
            .ToListAsync(ct);
        return Ok(history);
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private async Task<string> GenerateAssetTagAsync(long itemId, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var tag = $"AST-{itemId:0000}-{Random.Shared.Next(1000, 9999)}";
            if (!await assetDb.Assets.AnyAsync(a => a.AssetTag == tag, ct))
            {
                return tag;
            }
        }
        return $"AST-{itemId:0000}-{DateTime.UtcNow.Ticks % 100000}";
    }

    private async Task<bool> IsLocationAllowedAsync(long locationId, CancellationToken ct)
    {
        if (tenantContext.ScopedUnitIds.Count == 0) return true;
        return await orgDb.Locations.AnyAsync(l => l.Id == locationId && tenantContext.ScopedUnitIds.Contains(l.OrgUnitId), ct);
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
