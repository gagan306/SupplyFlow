using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Domain.Modules;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.Modules.Assets.Infrastructure;
using SupplyFlow.Modules.Audit.Infrastructure;
using SupplyFlow.Modules.Catalog.Infrastructure;
using SupplyFlow.Modules.Loans.Infrastructure;
using SupplyFlow.Modules.Notifications.Infrastructure;
using SupplyFlow.Modules.Organization.Infrastructure;
using SupplyFlow.Modules.Requests.Domain;
using SupplyFlow.Modules.Requests.Infrastructure;
using SupplyFlow.Modules.Stock.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/dashboard")]
[Authorize]
public sealed class DashboardController(
    ITenantContext tenantContext,
    IOptionsSnapshot<ModuleOptions> moduleOptions,
    IOrganizationOverviewReader orgReader,
    ICatalogOverviewReader catalogReader,
    IBarcodeOverviewReader barcodeReader,
    IStockOverviewReader stockReader,
    IAssetOverviewReader assetReader,
    ILoanOverviewReader loanReader,
    IRequestOverviewReader requestReader,
    INotificationOverviewReader notifyReader,
    IAuditOverviewReader auditReader,
    OrganizationDbContext orgDb,
    StockDbContext stockDb,
    AssetDbContext assetDb,
    CatalogDbContext catalogDb,
    LoanDbContext loanDb,
    RequestDbContext requestDb,
    NotifyDbContext notifyDb,
    AuditDbContext auditDb,
    IDistributedCache cache) : ControllerBase
{
    public sealed record DashboardActionItem(
        string Id,
        string Category,
        string Title,
        string Subtitle,
        string Severity,
        string TargetModule);

    public sealed record RoleDashboardDto(
        string Role,
        long? OrganizationId,
        string? ActiveUnitPath,
        IReadOnlyDictionary<string, bool> EnabledModules,
        OrganizationOverviewDto? Organization,
        CatalogOverviewDto? Catalog,
        BarcodeOverviewDto? Barcode,
        StockOverviewDto? Stock,
        AssetOverviewDto? Assets,
        LoanOverviewDto? Loans,
        RequestOverviewDto? Requests,
        NotificationOverviewDto? Notifications,
        AuditOverviewDto? Audit,
        IReadOnlyList<DashboardActionItem> ActionQueue,
        DateTime GeneratedAtUtc);

    [HttpGet("summary")]
    public async Task<ActionResult<RoleDashboardDto>> GetSummary(CancellationToken ct)
    {
        // Read-heavy aggregate cached for a short time in Redis (or memory when Redis
        // is not configured). Caching must never break the dashboard.
        var cacheKey = $"dashboard:v1:{tenantContext.OrganizationId}:{tenantContext.UserId}:{tenantContext.ActiveOrgUnitId}";
        var jsonOptions = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        try
        {
            var cached = await cache.GetStringAsync(cacheKey, ct);
            if (!string.IsNullOrWhiteSpace(cached))
            {
                var cachedDto = System.Text.Json.JsonSerializer.Deserialize<RoleDashboardDto>(cached, jsonOptions);
                if (cachedDto is not null) return Ok(cachedDto);
            }
        }
        catch (Exception)
        {
            // Cache unavailable: fall through to the live query.
        }

        var flags = moduleOptions.Value;
        var enabledMap = ModuleIds.All.ToDictionary(m => m, m => flags.IsEnabled(m));

        var scopedUnitIds = tenantContext.ScopedUnitIds;
        List<long> allowedLocationIds = [];
        if (enabledMap[ModuleIds.Organization] && scopedUnitIds.Count > 0)
        {
            allowedLocationIds = await orgDb.Locations.AsNoTracking()
                .Where(l => scopedUnitIds.Contains(l.OrgUnitId))
                .Select(l => l.Id)
                .ToListAsync(ct);
        }

        OrganizationOverviewDto? orgOverview = enabledMap[ModuleIds.Organization] && tenantContext.HasPermission(PermissionNames.OrgRead)
            ? await orgReader.GetOverviewAsync(tenantContext.OrganizationId, tenantContext.ActiveOrgUnitPath, ct)
            : null;

        CatalogOverviewDto? catalogOverview = enabledMap[ModuleIds.Catalog] && tenantContext.HasPermission(PermissionNames.CatalogRead) && tenantContext.OrganizationId.HasValue
            ? await catalogReader.GetOverviewAsync(tenantContext.OrganizationId, ct)
            : null;

        BarcodeOverviewDto? barcodeOverview = enabledMap[ModuleIds.Barcode] && tenantContext.HasPermission(PermissionNames.BarcodeRead) && tenantContext.OrganizationId.HasValue
            ? await barcodeReader.GetOverviewAsync(tenantContext.OrganizationId, ct)
            : null;

        StockOverviewDto? stockOverview = enabledMap[ModuleIds.Stock] && tenantContext.HasPermission(PermissionNames.StockRead) && tenantContext.OrganizationId.HasValue
            ? await stockReader.GetOverviewAsync(tenantContext.OrganizationId, allowedLocationIds, ct)
            : null;

        AssetOverviewDto? assetOverview = enabledMap[ModuleIds.Assets] && tenantContext.HasPermission(PermissionNames.AssetsRead) && tenantContext.OrganizationId.HasValue
            ? await assetReader.GetOverviewAsync(tenantContext.OrganizationId, allowedLocationIds, ct)
            : null;

        LoanOverviewDto? loanOverview = enabledMap[ModuleIds.Loans] && (tenantContext.HasPermission(PermissionNames.LoansReadUnit) || tenantContext.HasPermission(PermissionNames.LoansReadSelf)) && tenantContext.OrganizationId.HasValue
            ? await loanReader.GetOverviewAsync(tenantContext.OrganizationId, tenantContext.UserId, ct)
            : null;

        RequestOverviewDto? requestOverview = enabledMap[ModuleIds.Requests] && tenantContext.HasPermission(PermissionNames.RequestsRead) && tenantContext.OrganizationId.HasValue
            ? await requestReader.GetOverviewAsync(tenantContext.OrganizationId, scopedUnitIds, ct)
            : null;

        NotificationOverviewDto? notifyOverview = enabledMap[ModuleIds.Notifications] && tenantContext.HasPermission(PermissionNames.NotificationsRead) && tenantContext.OrganizationId.HasValue
            ? await notifyReader.GetOverviewAsync(tenantContext.OrganizationId, tenantContext.UserId, ct)
            : null;

        AuditOverviewDto? auditOverview = enabledMap[ModuleIds.Audit] && tenantContext.HasPermission(PermissionNames.AuditRead)
            ? await auditReader.GetOverviewAsync(tenantContext.OrganizationId, ct)
            : null;

        var queue = await BuildRoleActionQueueAsync(enabledMap, allowedLocationIds, ct);

        var dto = new RoleDashboardDto(
            tenantContext.ActiveRole ?? RoleNames.Staff,
            tenantContext.OrganizationId,
            tenantContext.ActiveOrgUnitPath,
            enabledMap,
            orgOverview,
            catalogOverview,
            barcodeOverview,
            stockOverview,
            assetOverview,
            loanOverview,
            requestOverview,
            notifyOverview,
            auditOverview,
            queue,
            DateTime.UtcNow);

        try
        {
            await cache.SetStringAsync(cacheKey,
                System.Text.Json.JsonSerializer.Serialize(dto, jsonOptions),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30) },
                ct);
        }
        catch (Exception)
        {
            // Cache unavailable: the response is already correct.
        }

        return Ok(dto);
    }

    private async Task<IReadOnlyList<DashboardActionItem>> BuildRoleActionQueueAsync(
        IReadOnlyDictionary<string, bool> enabled,
        IReadOnlyList<long> allowedLocationIds,
        CancellationToken ct)
    {
        var items = new List<DashboardActionItem>();

        if (tenantContext.IsPlatformAdmin && enabled[ModuleIds.Organization])
        {
            var orgs = await orgDb.Organizations.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(o => !o.IsDeleted)
                .OrderByDescending(o => o.CreatedAt)
                .Take(5)
                .ToListAsync(ct);

            foreach (var o in orgs)
            {
                items.Add(new DashboardActionItem(
                    $"org-{o.Id}",
                    "Tenant",
                    o.Name,
                    o.IsActive ? "Active organization" : "Inactive organization",
                    "info",
                    "organization"));
            }
        }

        if (enabled[ModuleIds.Requests] && tenantContext.HasPermission(PermissionNames.RequestsApprove) && tenantContext.OrganizationId.HasValue)
        {
            var pending = await requestDb.SupplyRequests.AsNoTracking()
                .Where(r => r.Status == SupplyRequestStatus.Submitted || r.Status == SupplyRequestStatus.Escalated)
                .Where(r => tenantContext.ScopedUnitIds.Count == 0 || tenantContext.ScopedUnitIds.Contains(r.SupplyingUnitId) || tenantContext.ScopedUnitIds.Contains(r.RequestingUnitId))
                .OrderByDescending(r => r.CreatedAt)
                .Take(5)
                .ToListAsync(ct);

            foreach (var r in pending)
            {
                items.Add(new DashboardActionItem(
                    $"req-{r.Id}",
                    "Approval",
                    $"{r.RequestNumber} ({r.Priority})",
                    r.Reason,
                    r.Priority == RequestPriority.Urgent ? "critical" : "warning",
                    "requests"));
            }
        }

        if (enabled[ModuleIds.Loans] && tenantContext.OrganizationId.HasValue)
        {
            var loanQuery = loanDb.Loans.AsNoTracking()
                .Where(l => l.Status == Modules.Loans.Domain.LoanStatus.Open || l.Status == Modules.Loans.Domain.LoanStatus.Overdue);

            if (!tenantContext.HasPermission(PermissionNames.LoansReadUnit) && tenantContext.UserId.HasValue)
            {
                loanQuery = loanQuery.Where(l => l.BorrowerUserId == tenantContext.UserId.Value);
            }

            var activeLoans = await loanQuery.OrderBy(l => l.DueAt).Take(4).ToListAsync(ct);
            var loanAssetIds = activeLoans.Select(l => l.AssetId).Distinct().ToList();
            var loanAssetTags = (await assetDb.Assets.AsNoTracking()
                    .Where(a => loanAssetIds.Contains(a.Id))
                    .Select(a => new { a.Id, a.AssetTag })
                    .ToListAsync(ct))
                .ToDictionary(a => a.Id, a => a.AssetTag);

            foreach (var l in activeLoans)
            {
                var overdue = l.Status == Modules.Loans.Domain.LoanStatus.Overdue || l.DueAt < DateTime.UtcNow;
                items.Add(new DashboardActionItem(
                    $"loan-{l.Id}",
                    overdue ? "Overdue Loan" : "Active Loan",
                    loanAssetTags.GetValueOrDefault(l.AssetId, "Borrowed equipment"),
                    $"{(overdue ? "Was due" : "Due")} {l.DueAt:yyyy-MM-dd}",
                    overdue ? "critical" : "info",
                    "loans"));
            }
        }

        if (enabled[ModuleIds.Stock] && tenantContext.HasPermission(PermissionNames.StockRead) && tenantContext.OrganizationId.HasValue)
        {
            var lowBalances = await stockDb.StockBalances.AsNoTracking()
                .Where(b => allowedLocationIds.Count == 0 || allowedLocationIds.Contains(b.LocationId))
                .Where(b => (b.Quantity - b.ReservedQty) <= 20)
                .OrderBy(b => b.Quantity - b.ReservedQty)
                .Take(4)
                .ToListAsync(ct);

            var lowItemIds = lowBalances.Select(b => b.ItemId).Distinct().ToList();
            var lowItemNames = (await catalogDb.Items.AsNoTracking()
                    .Where(i => lowItemIds.Contains(i.Id))
                    .Select(i => new { i.Id, i.Name })
                    .ToListAsync(ct))
                .ToDictionary(i => i.Id, i => i.Name);
            var lowLocationIds = lowBalances.Select(b => b.LocationId).Distinct().ToList();
            var lowLocationNames = (await orgDb.Locations.AsNoTracking()
                    .Where(l => lowLocationIds.Contains(l.Id))
                    .Select(l => new { l.Id, l.Name })
                    .ToListAsync(ct))
                .ToDictionary(l => l.Id, l => l.Name);

            foreach (var b in lowBalances)
            {
                var available = b.Quantity - b.ReservedQty;
                items.Add(new DashboardActionItem(
                    $"stock-{b.Id}",
                    "Low Stock",
                    lowItemNames.GetValueOrDefault(b.ItemId, "Supply item"),
                    $"{lowLocationNames.GetValueOrDefault(b.LocationId, "Store room")} • {available} ready",
                    available <= 5 ? "critical" : "warning",
                    "stock"));
            }
        }

        if (enabled[ModuleIds.Assets] && tenantContext.HasPermission(PermissionNames.AssetsRead) && tenantContext.OrganizationId.HasValue)
        {
            var maintAssets = await assetDb.Assets.AsNoTracking()
                .Where(a => allowedLocationIds.Count == 0 || allowedLocationIds.Contains(a.LocationId))
                .Where(a => a.Status == Modules.Assets.Domain.AssetStatus.Maintenance)
                .Take(3)
                .ToListAsync(ct);

            foreach (var a in maintAssets)
            {
                items.Add(new DashboardActionItem(
                    $"asset-{a.Id}",
                    "Maintenance",
                    a.AssetTag,
                    $"Condition: {a.Condition} • In repair",
                    "warning",
                    "assets"));
            }
        }

        if (enabled[ModuleIds.Notifications] && tenantContext.UserId.HasValue && tenantContext.OrganizationId.HasValue)
        {
            var unread = await notifyDb.Notifications.AsNoTracking()
                .Where(n => n.UserId == tenantContext.UserId.Value && !n.IsRead)
                .OrderByDescending(n => n.CreatedAt)
                .Take(3)
                .ToListAsync(ct);

            foreach (var n in unread)
            {
                items.Add(new DashboardActionItem(
                    $"notif-{n.Id}",
                    "Alert",
                    n.Title,
                    n.Body,
                    "info",
                    "notifications"));
            }
        }

        if (enabled[ModuleIds.Audit] && tenantContext.HasPermission(PermissionNames.AuditRead))
        {
            var latestAudit = await auditDb.AuditLogs.AsNoTracking()
                .Where(a => !tenantContext.OrganizationId.HasValue || a.OrganizationId == tenantContext.OrganizationId)
                .OrderByDescending(a => a.CreatedAt)
                .Take(3)
                .ToListAsync(ct);

            foreach (var a in latestAudit)
            {
                items.Add(new DashboardActionItem(
                    $"audit-{a.Id}",
                    "Audit",
                    "Change recorded",
                    $"{a.EntityType} by {a.CreatedBy}",
                    "neutral",
                    "audit"));
            }
        }

        return items;
    }
}
