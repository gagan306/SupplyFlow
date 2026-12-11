using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.Api.Reporting;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Assets.Infrastructure;
using SupplyFlow.Modules.Audit;
using SupplyFlow.Modules.Catalog.Domain;
using SupplyFlow.Modules.Catalog.Infrastructure;
using SupplyFlow.Modules.Identity.Infrastructure;
using SupplyFlow.Modules.Loans.Domain;
using SupplyFlow.Modules.Loans.Infrastructure;
using SupplyFlow.Modules.Organization.Infrastructure;
using SupplyFlow.Modules.Requests.Domain;
using SupplyFlow.Modules.Requests.Infrastructure;
using SupplyFlow.Modules.Stock.Domain;
using SupplyFlow.Modules.Stock.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/reports")]
[Authorize]
public sealed class ReportsController(
    OrganizationDbContext orgDb,
    CatalogDbContext catalogDb,
    StockDbContext stockDb,
    LoanDbContext loanDb,
    AssetDbContext assetDb,
    IdentityDbContext identityDb,
    RequestDbContext requestDb,
    ITenantContext tenantContext,
    IAuditWriter auditWriter) : ControllerBase
{
    // ------------------------------------------------------------------
    // Reports (json | excel | pdf)
    // ------------------------------------------------------------------

    [HttpGet("stock-by-branch")]
    [RequirePermission(PermissionNames.AuditRead)]
    public async Task<IActionResult> StockByBranch([FromQuery] string format = "json", CancellationToken ct = default)
    {
        var locations = await ScopedLocationsAsync(ct);
        var locationIds = locations.Select(l => l.Id).ToList();
        var unitNames = await UnitNameMapAsync(ct);
        var balances = await stockDb.StockBalances.AsNoTracking()
            .Where(b => locationIds.Contains(b.LocationId))
            .ToListAsync(ct);
        var items = await catalogDb.Items.AsNoTracking()
            .Select(i => new { i.Id, i.Name, i.Sku })
            .ToListAsync(ct);
        var itemMap = items.ToDictionary(i => i.Id);

        var rows = balances
            .OrderBy(b => b.LocationId).ThenBy(b => b.ItemId)
            .Select(b =>
            {
                var location = locations.FirstOrDefault(l => l.Id == b.LocationId);
                var unit = location is not null && unitNames.TryGetValue(location.OrgUnitId, out var name) ? name : string.Empty;
                itemMap.TryGetValue(b.ItemId, out var item);
                return (IReadOnlyList<object?>)
                [
                    unit,
                    location?.Name ?? $"Location #{b.LocationId}",
                    item?.Name ?? $"Item #{b.ItemId}",
                    item?.Sku ?? string.Empty,
                    b.Quantity,
                    b.ReservedQty,
                    b.Quantity - b.ReservedQty
                ];
            })
            .ToList();

        return TableEndpoint(
            new ReportTable("Stock by branch",
                ["Unit", "Location", "Item", "SKU", "On hand", "Reserved", "Available"], rows),
            format);
    }

    [HttpGet("overdue-loans")]
    [RequirePermission(PermissionNames.AuditRead)]
    public async Task<IActionResult> OverdueLoans([FromQuery] string format = "json", CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var loans = await loanDb.Loans.AsNoTracking()
            .Where(l => l.Status == LoanStatus.Overdue || (l.Status == LoanStatus.Open && l.DueAt < now))
            .OrderBy(l => l.DueAt)
            .ToListAsync(ct);

        var assetIds = loans.Select(l => l.AssetId).Distinct().ToList();
        var assetTags = (await assetDb.Assets.AsNoTracking()
                .Where(a => assetIds.Contains(a.Id))
                .Select(a => new { a.Id, a.AssetTag })
                .ToListAsync(ct))
            .ToDictionary(a => a.Id, a => a.AssetTag);

        var borrowerIds = loans.Select(l => l.BorrowerUserId).Distinct().ToList();
        var borrowers = (await identityDb.Users.AsNoTracking()
                .Where(u => borrowerIds.Contains(u.Id))
                .Select(u => new { u.Id, u.FullName })
                .ToListAsync(ct))
            .ToDictionary(u => u.Id, u => u.FullName);

        var rows = loans.Select(l => (IReadOnlyList<object?>)
        [
            l.Id,
            assetTags.GetValueOrDefault(l.AssetId, $"Asset #{l.AssetId}"),
            borrowers.GetValueOrDefault(l.BorrowerUserId, $"User #{l.BorrowerUserId}"),
            l.IssuedAt,
            l.DueAt,
            Math.Max(0, (int)(now - l.DueAt).TotalDays),
            l.Status.ToString()
        ]).ToList();

        return TableEndpoint(
            new ReportTable("Overdue loans",
                ["Loan", "Asset", "Borrower", "Issued", "Due", "Days late", "Status"], rows),
            format);
    }

    [HttpGet("usage-by-department")]
    [RequirePermission(PermissionNames.AuditRead)]
    public async Task<IActionResult> UsageByDepartment(
        [FromQuery] int days = 90,
        [FromQuery] string format = "json",
        CancellationToken ct = default)
    {
        var since = DateTime.UtcNow.AddDays(-Math.Clamp(days, 1, 365));
        var locations = await ScopedLocationsAsync(ct);
        var locationUnit = locations.ToDictionary(l => l.Id, l => l.OrgUnitId);
        var unitNames = await UnitNameMapAsync(ct);

        var issues = await stockDb.StockMovements.AsNoTracking()
            .Where(m => m.MovementType == StockMovementType.Issue && m.CreatedAt >= since)
            .ToListAsync(ct);

        var loans = await loanDb.Loans.AsNoTracking()
            .Where(l => l.IssuedAt >= since)
            .ToListAsync(ct);
        var borrowerIds = loans.Select(l => l.BorrowerUserId).Distinct().ToList();
        var borrowerUnits = (await identityDb.Users.AsNoTracking()
                .Where(u => borrowerIds.Contains(u.Id))
                .Select(u => new { u.Id, u.OrgUnitId })
                .ToListAsync(ct))
            .ToDictionary(u => u.Id, u => u.OrgUnitId);

        var issuedByUnit = issues
            .Where(m => locationUnit.ContainsKey(m.LocationId))
            .GroupBy(m => locationUnit[m.LocationId])
            .ToDictionary(g => g.Key, g => (Qty: g.Sum(x => Math.Abs(x.Quantity)), Count: g.Count()));

        var loansByUnit = loans
            .Select(l => borrowerUnits.GetValueOrDefault(l.BorrowerUserId))
            .Where(id => id.HasValue)
            .GroupBy(id => id!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var unitIds = issuedByUnit.Keys.Union(loansByUnit.Keys)
            .Union(unitNames.Keys.Where(id => issuedByUnit.ContainsKey(id) || loansByUnit.ContainsKey(id)))
            .Distinct();

        var rows = unitIds
            .Select(unitId =>
            {
                var issued = issuedByUnit.GetValueOrDefault(unitId);
                return (IReadOnlyList<object?>)
                [
                    unitNames.GetValueOrDefault(unitId, $"Unit #{unitId}"),
                    issued.Qty,
                    issued.Count,
                    loansByUnit.GetValueOrDefault(unitId)
                ];
            })
            .OrderByDescending(r => Convert.ToDecimal(r[1]))
            .ToList();

        return TableEndpoint(
            new ReportTable($"Usage by department (last {days} days)",
                ["Unit", "Consumables issued", "Issue movements", "Assets loaned"], rows),
            format);
    }

    [HttpGet("summary")]
    [RequirePermission(PermissionNames.AuditRead)]
    public async Task<IActionResult> Summary(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return Ok(new
        {
            OrganizationId = tenantContext.OrganizationId,
            OrgUnits = await orgDb.OrgUnits.AsNoTracking().CountAsync(ct),
            Locations = await orgDb.Locations.AsNoTracking().CountAsync(ct),
            CatalogItems = await catalogDb.Items.AsNoTracking().CountAsync(ct),
            StockBalances = await stockDb.StockBalances.AsNoTracking().CountAsync(ct),
            StockOnHand = await stockDb.StockBalances.AsNoTracking().SumAsync(b => (decimal?)b.Quantity, ct) ?? 0,
            Assets = await assetDb.Assets.AsNoTracking().CountAsync(ct),
            OpenLoans = await loanDb.Loans.AsNoTracking().CountAsync(l => l.Status == LoanStatus.Open, ct),
            OverdueLoans = await loanDb.Loans.AsNoTracking().CountAsync(l => l.Status == LoanStatus.Overdue || (l.Status == LoanStatus.Open && l.DueAt < now), ct),
            OpenRequests = await requestDb.SupplyRequests.AsNoTracking().CountAsync(r =>
                r.Status == SupplyRequestStatus.Submitted ||
                r.Status == SupplyRequestStatus.Approved ||
                r.Status == SupplyRequestStatus.PartiallyApproved ||
                r.Status == SupplyRequestStatus.Dispatched, ct),
            GeneratedAtUtc = now
        });
    }

    // ------------------------------------------------------------------
    // Excel import / export
    // ------------------------------------------------------------------

    [HttpGet("items/export")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> ExportItems([FromQuery] string format = "excel", CancellationToken ct = default)
    {
        var items = await catalogDb.Items.AsNoTracking().OrderBy(i => i.Sku).ToListAsync(ct);
        var categories = await catalogDb.Categories.AsNoTracking().ToListAsync(ct);
        var uoms = await catalogDb.UnitsOfMeasure.AsNoTracking().ToListAsync(ct);
        var categoryNames = categories.ToDictionary(c => c.Id, c => c.Name);
        var uomNames = uoms.ToDictionary(u => u.Id, u => u.Name);

        var rows = items.Select(i => (IReadOnlyList<object?>)
        [
            i.Id,
            i.Sku,
            i.Name,
            categoryNames.GetValueOrDefault(i.CategoryId, string.Empty),
            uomNames.GetValueOrDefault(i.UomId, string.Empty),
            i.ItemKind.ToString(),
            i.ReorderLevel,
            i.IsActive
        ]).ToList();

        return TableEndpoint(
            new ReportTable("Items",
                ["Id", "SKU", "Name", "Category", "Unit", "Kind", "Reorder level", "Active"], rows),
            format);
    }

    [HttpPost("items/import")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> ImportItems([FromForm] IFormFile file, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }
        if (file.Length == 0)
        {
            return BadRequest(new ProblemDetails { Title = "An Excel file is required.", Status = 400 });
        }

        using var stream = file.OpenReadStream();
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheets.First();

        var headers = sheet.Row(1).CellsUsed()
            .Select(c => c.GetString().Trim())
            .ToList();
        int? HeaderIndex(params string[] names)
        {
            foreach (var name in names)
            {
                var idx = headers.FindIndex(h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) return idx;
            }
            return null;
        }

        var skuCol = HeaderIndex("Sku", "SKU");
        var nameCol = HeaderIndex("Name");
        if (skuCol is null || nameCol is null)
        {
            return BadRequest(new ProblemDetails { Title = "The sheet needs 'Sku' and 'Name' header columns.", Status = 400 });
        }
        var categoryCol = HeaderIndex("Category");
        var unitCol = HeaderIndex("Unit", "UoM");
        var kindCol = HeaderIndex("ItemKind", "Kind");
        var reorderCol = HeaderIndex("ReorderLevel", "Reorder level");
        var descriptionCol = HeaderIndex("Description");

        var orgId = tenantContext.OrganizationId.Value;
        var existingItems = await catalogDb.Items.ToListAsync(ct);
        var existingSkus = existingItems.Select(i => i.Sku).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var categories = await catalogDb.Categories.ToListAsync(ct);
        var uoms = await catalogDb.UnitsOfMeasure.ToListAsync(ct);

        var imported = 0;
        var skipped = 0;
        var errors = new List<string>();
        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;

        for (var rowNumber = 2; rowNumber <= lastRow; rowNumber++)
        {
            var row = sheet.Row(rowNumber);
            var sku = skuCol is null ? string.Empty : row.Cell(skuCol.Value + 1).GetString().Trim();
            var name = nameCol is null ? string.Empty : row.Cell(nameCol.Value + 1).GetString().Trim();
            if (string.IsNullOrWhiteSpace(sku) && string.IsNullOrWhiteSpace(name))
            {
                continue;
            }
            if (string.IsNullOrWhiteSpace(sku) || string.IsNullOrWhiteSpace(name))
            {
                errors.Add($"Row {rowNumber}: Sku and Name are required.");
                skipped++;
                continue;
            }
            if (!existingSkus.Add(sku))
            {
                errors.Add($"Row {rowNumber}: SKU '{sku}' already exists (skipped).");
                skipped++;
                continue;
            }

            var categoryName = categoryCol is null ? "General" : row.Cell(categoryCol.Value + 1).GetString().Trim();
            if (string.IsNullOrWhiteSpace(categoryName)) categoryName = "General";
            var category = categories.FirstOrDefault(c => c.Name.Equals(categoryName, StringComparison.OrdinalIgnoreCase));
            if (category is null)
            {
                category = new Category { OrganizationId = orgId, Name = categoryName, CreatedBy = tenantContext.UserEmail };
                catalogDb.Categories.Add(category);
                categories.Add(category);
            }

            var unitName = unitCol is null ? "Piece" : row.Cell(unitCol.Value + 1).GetString().Trim();
            if (string.IsNullOrWhiteSpace(unitName)) unitName = "Piece";
            var uom = uoms.FirstOrDefault(u => u.Name.Equals(unitName, StringComparison.OrdinalIgnoreCase));
            if (uom is null)
            {
                uom = new UnitOfMeasure { OrganizationId = orgId, Name = unitName, Symbol = unitName[..Math.Min(3, unitName.Length)].ToLowerInvariant(), CreatedBy = tenantContext.UserEmail };
                catalogDb.UnitsOfMeasure.Add(uom);
                uoms.Add(uom);
            }

            var kindText = kindCol is null ? "Consumable" : row.Cell(kindCol.Value + 1).GetString().Trim();
            var kind = Enum.TryParse<ItemKind>(kindText, true, out var parsedKind) ? parsedKind : ItemKind.Consumable;
            decimal.TryParse(reorderCol is null ? "0" : row.Cell(reorderCol.Value + 1).GetString(), out var reorder);

            catalogDb.Items.Add(new Item
            {
                OrganizationId = orgId,
                CategoryId = category.Id,
                UomId = uom.Id,
                Sku = sku,
                Name = name,
                Description = descriptionCol is null ? string.Empty : row.Cell(descriptionCol.Value + 1).GetString().Trim(),
                ItemKind = kind,
                ReorderLevel = reorder,
                CreatedBy = tenantContext.UserEmail
            });
            imported++;
        }

        await catalogDb.SaveChangesAsync(ct);
        await auditWriter.WriteAsync(tenantContext.OrganizationId, tenantContext.UserId, tenantContext.UserEmail,
            "Report.ItemsImported", "Item", "batch", $"Imported={imported},Skipped={skipped}", ct: ct);

        return Ok(new { Imported = imported, Skipped = skipped, Errors = errors.Take(25) });
    }

    [HttpGet("opening-stock/export")]
    [RequirePermission(PermissionNames.StockRead)]
    public async Task<IActionResult> ExportOpeningStock([FromQuery] string format = "excel", CancellationToken ct = default)
    {
        var balances = await stockDb.StockBalances.AsNoTracking().OrderBy(b => b.LocationId).ToListAsync(ct);
        var items = await catalogDb.Items.AsNoTracking().Select(i => new { i.Id, i.Sku, i.Name }).ToListAsync(ct);
        var locations = await orgDb.Locations.AsNoTracking().Select(l => new { l.Id, l.Name }).ToListAsync(ct);
        var itemMap = items.ToDictionary(i => i.Id);
        var locationMap = locations.ToDictionary(l => l.Id, l => l.Name);

        var rows = balances.Select(b => (IReadOnlyList<object?>)
        [
            itemMap.GetValueOrDefault(b.ItemId)?.Sku ?? string.Empty,
            itemMap.GetValueOrDefault(b.ItemId)?.Name ?? $"Item #{b.ItemId}",
            locationMap.GetValueOrDefault(b.LocationId, $"Location #{b.LocationId}"),
            b.Quantity,
            b.ReservedQty
        ]).ToList();

        return TableEndpoint(
            new ReportTable("Opening stock",
                ["Item SKU", "Item", "Location", "Quantity", "Reserved"], rows),
            format);
    }

    [HttpPost("opening-stock/import")]
    [RequirePermission(PermissionNames.StockWrite)]
    public async Task<IActionResult> ImportOpeningStock([FromForm] IFormFile file, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }
        if (file.Length == 0)
        {
            return BadRequest(new ProblemDetails { Title = "An Excel file is required.", Status = 400 });
        }

        using var stream = file.OpenReadStream();
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheets.First();
        var headers = sheet.Row(1).CellsUsed().Select(c => c.GetString().Trim()).ToList();
        int? Find(string name) => headers.FindIndex(h => h.Equals(name, StringComparison.OrdinalIgnoreCase)) is var i && i >= 0 ? i : null;

        var skuCol = Find("ItemSku") ?? Find("SKU");
        var locationCol = Find("Location") ?? Find("LocationName");
        var qtyCol = Find("Quantity");
        if (skuCol is null || locationCol is null || qtyCol is null)
        {
            return BadRequest(new ProblemDetails { Title = "The sheet needs 'ItemSku', 'Location' and 'Quantity' columns.", Status = 400 });
        }

        var items = await catalogDb.Items.AsNoTracking().ToListAsync(ct);
        var locations = await orgDb.Locations.AsNoTracking().ToListAsync(ct);
        var orgId = tenantContext.OrganizationId.Value;

        var imported = 0;
        var errors = new List<string>();
        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;

        for (var rowNumber = 2; rowNumber <= lastRow; rowNumber++)
        {
            var row = sheet.Row(rowNumber);
            var sku = row.Cell(skuCol.Value + 1).GetString().Trim();
            var locationName = row.Cell(locationCol.Value + 1).GetString().Trim();
            if (string.IsNullOrWhiteSpace(sku) && string.IsNullOrWhiteSpace(locationName)) continue;

            var item = items.FirstOrDefault(i => i.Sku.Equals(sku, StringComparison.OrdinalIgnoreCase));
            if (item is null)
            {
                errors.Add($"Row {rowNumber}: item SKU '{sku}' not found.");
                continue;
            }
            var location = locations.FirstOrDefault(l => l.Name.Equals(locationName, StringComparison.OrdinalIgnoreCase));
            if (location is null)
            {
                errors.Add($"Row {rowNumber}: location '{locationName}' not found.");
                continue;
            }
            if (!decimal.TryParse(row.Cell(qtyCol.Value + 1).GetString(), out var quantity) || quantity <= 0)
            {
                errors.Add($"Row {rowNumber}: quantity must be a positive number.");
                continue;
            }

            var balance = await stockDb.StockBalances
                .FirstOrDefaultAsync(b => b.ItemId == item.Id && b.LocationId == location.Id, ct);
            if (balance is null)
            {
                balance = new StockBalance
                {
                    OrganizationId = orgId,
                    ItemId = item.Id,
                    LocationId = location.Id,
                    Quantity = 0,
                    CreatedBy = tenantContext.UserEmail
                };
                stockDb.StockBalances.Add(balance);
            }
            balance.Quantity += quantity;
            stockDb.StockMovements.Add(new StockMovement
            {
                OrganizationId = orgId,
                ItemId = item.Id,
                LocationId = location.Id,
                MovementType = StockMovementType.Adjust,
                Quantity = quantity,
                ReferenceType = "OpeningBalanceImport",
                Note = "Opening stock import",
                CreatedBy = tenantContext.UserEmail
            });
            imported++;
        }

        try
        {
            await stockDb.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails { Title = "A stock balance changed during the import. Re-run the file.", Status = 409 });
        }

        await auditWriter.WriteAsync(tenantContext.OrganizationId, tenantContext.UserId, tenantContext.UserEmail,
            "Report.OpeningStockImported", "StockBalance", "batch", $"Imported={imported}", ct: ct);

        return Ok(new { Imported = imported, Errors = errors.Take(25) });
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private IActionResult TableEndpoint(ReportTable table, string format)
    {
        var slug = new string(table.Title.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray()).Trim('-');
        return format.ToLowerInvariant() switch
        {
            "excel" or "xlsx" => File(ReportExport.ToExcel(table),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{slug}.xlsx"),
            "pdf" => File(ReportExport.ToPdf(table), "application/pdf", $"{slug}.pdf"),
            _ => Ok(new { table.Title, table.Columns, Rows = table.Rows })
        };
    }

    private async Task<List<Modules.Organization.Domain.Location>> ScopedLocationsAsync(CancellationToken ct)
    {
        var query = orgDb.Locations.AsNoTracking().AsQueryable();
        if (tenantContext.ScopedUnitIds.Count > 0)
        {
            query = query.Where(l => tenantContext.ScopedUnitIds.Contains(l.OrgUnitId));
        }
        return await query.ToListAsync(ct);
    }

    private async Task<Dictionary<long, string>> UnitNameMapAsync(CancellationToken ct)
    {
        var query = orgDb.OrgUnits.AsNoTracking().AsQueryable();
        if (tenantContext.ScopedUnitIds.Count > 0)
        {
            query = query.Where(u => tenantContext.ScopedUnitIds.Contains(u.Id));
        }
        return (await query.Select(u => new { u.Id, u.Name }).ToListAsync(ct))
            .ToDictionary(u => u.Id, u => u.Name);
    }
}
