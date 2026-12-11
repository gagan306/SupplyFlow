using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Assets.Infrastructure;
using SupplyFlow.Modules.Barcode.Domain;
using SupplyFlow.Modules.Barcode.Generation;
using SupplyFlow.Modules.Barcode.Infrastructure;
using SupplyFlow.Modules.Catalog.Infrastructure;
using SupplyFlow.Modules.Identity.Infrastructure;
using SupplyFlow.Modules.Organization.Infrastructure;
using ZXing;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/barcode")]
[Authorize]
public sealed class BarcodeController(
    BarcodeDbContext db,
    CatalogDbContext catalogDb,
    OrganizationDbContext orgDb,
    AssetDbContext assetDb,
    IdentityDbContext identityDb,
    ITenantContext tenantContext,
    BarcodeImageGenerator imageGenerator,
    BarcodePdfGenerator pdfGenerator) : ControllerBase
{
    public sealed record GenerateBarcodeRequest(BarcodeSymbology Symbology, BarcodeTargetType TargetType, long TargetId, string? CustomCode);
    public sealed record UpdateBarcodeRequest(bool IsActive, bool MarkPrinted);
    public sealed record LabelBatchRequest(int Count, string FileUrl);

    [HttpGet("codes")]
    [RequirePermission(PermissionNames.BarcodeRead)]
    public async Task<IActionResult> GetCodes([FromQuery] string? targetType, CancellationToken ct = default)
    {
        var query = db.Barcodes.AsNoTracking().AsQueryable();
        if (Enum.TryParse<BarcodeTargetType>(targetType, true, out var parsed))
        {
            query = query.Where(b => b.TargetType == parsed);
        }
        return Ok(await query.OrderByDescending(b => b.GeneratedAt).ToListAsync(ct));
    }

    [HttpGet("codes/{id:long}")]
    [RequirePermission(PermissionNames.BarcodeRead)]
    public async Task<IActionResult> GetCode(long id, CancellationToken ct)
    {
        var record = await db.Barcodes.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        return record is null
            ? NotFound(new ProblemDetails { Title = "Barcode not found.", Status = 404 })
            : Ok(record);
    }

    [HttpGet("lookup/{code}")]
    [RequirePermission(PermissionNames.BarcodeRead)]
    public async Task<IActionResult> Lookup(string code, CancellationToken ct)
    {
        var normalized = code.Trim();
        var record = await db.Barcodes.AsNoTracking()
            .FirstOrDefaultAsync(b => b.Code == normalized && b.IsActive, ct);

        if (record is null)
        {
            return NotFound(new ProblemDetails { Title = "Barcode not found in active organization.", Status = 404 });
        }

        return Ok(new
        {
            record.Id,
            record.Code,
            Symbology = record.Symbology.ToString(),
            TargetType = record.TargetType.ToString(),
            record.TargetId,
            record.GeneratedAt
        });
    }

    [HttpPost("codes")]
    [RequirePermission(PermissionNames.BarcodeGenerate)]
    public async Task<IActionResult> Generate([FromBody] GenerateBarcodeRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }

        var prefix = req.TargetType.ToString().ToUpperInvariant()[..3];
        var code = string.IsNullOrWhiteSpace(req.CustomCode)
            ? $"{prefix}-{req.TargetId}-{Random.Shared.Next(1000, 9999)}"
            : req.CustomCode.Trim().ToUpperInvariant();

        if (await db.Barcodes.AnyAsync(b => b.Code == code, ct))
        {
            return Conflict(new ProblemDetails { Title = "Barcode code already exists.", Status = 409 });
        }

        var entity = new BarcodeRecord
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            Code = code,
            Symbology = req.Symbology,
            TargetType = req.TargetType,
            TargetId = req.TargetId,
            IsActive = true,
            GeneratedAt = DateTime.UtcNow,
            CreatedBy = tenantContext.UserEmail
        };
        db.Barcodes.Add(entity);
        await db.SaveChangesAsync(ct);
        return Ok(entity);
    }

    [HttpPut("codes/{id:long}")]
    [RequirePermission(PermissionNames.BarcodeGenerate)]
    public async Task<IActionResult> UpdateCode(long id, [FromBody] UpdateBarcodeRequest req, CancellationToken ct)
    {
        var record = await db.Barcodes.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (record is null)
        {
            return NotFound(new ProblemDetails { Title = "Barcode not found.", Status = 404 });
        }

        record.IsActive = req.IsActive;
        if (req.MarkPrinted && record.PrintedAt is null)
        {
            record.PrintedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        return Ok(record);
    }

    [HttpDelete("codes/{id:long}")]
    [RequirePermission(PermissionNames.BarcodeGenerate)]
    public async Task<IActionResult> DeleteCode(long id, CancellationToken ct)
    {
        var record = await db.Barcodes.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (record is null)
        {
            return NotFound(new ProblemDetails { Title = "Barcode not found.", Status = 404 });
        }

        record.IsDeleted = true;
        record.IsActive = false;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Images, label sheets, ID cards and decoding
    // ------------------------------------------------------------------

    [HttpGet("codes/{id:long}/image")]
    [RequirePermission(PermissionNames.BarcodeRead)]
    public async Task<IActionResult> GetCodeImage(long id, [FromQuery] string format = "svg", CancellationToken ct = default)
    {
        var record = await db.Barcodes.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (record is null)
        {
            return NotFound(new ProblemDetails { Title = "Barcode not found.", Status = 404 });
        }

        if (string.Equals(format, "png", StringComparison.OrdinalIgnoreCase))
        {
            if (record.Symbology != BarcodeSymbology.QR)
            {
                return BadRequest(new ProblemDetails { Title = "PNG output is available for QR codes only. Use format=svg for Code128.", Status = 400 });
            }
            return File(imageGenerator.RenderPng(record.Code, record.Symbology), "image/png", $"{record.Code}.png");
        }

        var svg = imageGenerator.RenderSvg(record.Code, record.Symbology);
        return File(System.Text.Encoding.UTF8.GetBytes(svg), "image/svg+xml", $"{record.Code}.svg");
    }

    [HttpGet("labels/pdf")]
    [RequirePermission(PermissionNames.BarcodeRead)]
    public async Task<IActionResult> GetLabelSheetPdf([FromQuery] string ids, CancellationToken ct = default)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }

        var idList = ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => long.TryParse(x, out var v) ? v : 0)
            .Where(v => v > 0)
            .Distinct()
            .Take(60)
            .ToList();
        if (idList.Count == 0)
        {
            return BadRequest(new ProblemDetails { Title = "Provide at least one barcode id (ids=1,2,3).", Status = 400 });
        }

        var records = await db.Barcodes.AsNoTracking()
            .Where(b => idList.Contains(b.Id) && b.IsActive)
            .OrderBy(b => b.Id)
            .ToListAsync(ct);
        if (records.Count == 0)
        {
            return NotFound(new ProblemDetails { Title = "No active barcodes found for the supplied ids.", Status = 404 });
        }

        var names = await ResolveTargetNamesAsync(records, ct);
        var labels = records.Select(r => new LabelData(
            r.Code,
            names.GetValueOrDefault((r.TargetType, r.TargetId), $"{r.TargetType} #{r.TargetId}"),
            r.TargetType.ToString(),
            imageGenerator.RenderSvg(r.Code, r.Symbology, 4))).ToList();

        var pdf = pdfGenerator.RenderLabelSheet(labels);

        db.LabelBatches.Add(new LabelBatch
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            Count = labels.Count,
            FileUrl = $"inline:label-sheet-{DateTime.UtcNow:yyyyMMdd-HHmmss}.pdf",
            CreatedBy = tenantContext.UserEmail
        });
        await db.SaveChangesAsync(ct);

        return File(pdf, "application/pdf", $"supplyflow-labels-{DateTime.UtcNow:yyyyMMdd-HHmmss}.pdf");
    }

    [HttpGet("users/{userId:long}/card.pdf")]
    [RequirePermission(PermissionNames.BarcodeRead)]
    public async Task<IActionResult> GetStaffIdCard(long userId, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }

        var user = await identityDb.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
        {
            return NotFound(new ProblemDetails { Title = "User not found.", Status = 404 });
        }

        var record = await db.Barcodes.FirstOrDefaultAsync(
            b => b.TargetType == BarcodeTargetType.User && b.TargetId == userId && b.IsActive, ct);
        if (record is null)
        {
            var code = $"USR-{userId}";
            if (await db.Barcodes.AnyAsync(b => b.Code == code, ct))
            {
                code = $"USR-{userId}-{Random.Shared.Next(1000, 9999)}";
            }
            record = new BarcodeRecord
            {
                OrganizationId = tenantContext.OrganizationId.Value,
                Code = code,
                Symbology = BarcodeSymbology.QR,
                TargetType = BarcodeTargetType.User,
                TargetId = userId,
                IsActive = true,
                GeneratedAt = DateTime.UtcNow,
                CreatedBy = tenantContext.UserEmail
            };
            db.Barcodes.Add(record);
            await db.SaveChangesAsync(ct);
        }

        var unitName = user.OrgUnitId.HasValue
            ? await orgDb.OrgUnits.AsNoTracking().Where(u => u.Id == user.OrgUnitId.Value).Select(u => u.Name).FirstOrDefaultAsync(ct) ?? "Unassigned unit"
            : "Unassigned unit";
        var orgName = user.OrganizationId.HasValue
            ? await orgDb.Organizations.AsNoTracking().Where(o => o.Id == user.OrganizationId.Value).Select(o => o.Name).FirstOrDefaultAsync(ct) ?? string.Empty
            : string.Empty;
        var role = await identityDb.UserUnitRoles.AsNoTracking()
            .Where(r => r.UserId == userId && r.IsActive)
            .Select(r => r.RoleName)
            .FirstOrDefaultAsync(ct) ?? "Staff";

        var pdf = pdfGenerator.RenderIdCard(new IdCardData(
            user.FullName,
            role,
            unitName,
            orgName,
            record.Code,
            imageGenerator.RenderSvg(record.Code, record.Symbology, 4)));

        return File(pdf, "application/pdf", $"staff-card-{userId}.pdf");
    }

    [HttpPost("decode")]
    [RequirePermission(PermissionNames.BarcodeRead)]
    public async Task<IActionResult> Decode([FromForm] IFormFile file, CancellationToken ct)
    {
        if (file.Length == 0)
        {
            return BadRequest(new ProblemDetails { Title = "An image file is required.", Status = 400 });
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        buffer.Position = 0;

        PngReader.RgbaImage image;
        try
        {
            image = PngReader.Read(buffer);
        }
        catch (InvalidDataException ex)
        {
            return BadRequest(new ProblemDetails { Title = $"{ex.Message} Upload a non-interlaced PNG image.", Status = 400 });
        }

        var result = new BarcodeReaderGeneric().Decode(
            image.Pixels, image.Width, image.Height, RGBLuminanceSource.BitmapFormat.RGBA32);

        if (result is null)
        {
            return BadRequest(new ProblemDetails { Title = "No barcode or QR code could be read from the image.", Status = 400 });
        }

        return Ok(new { result.Text, Format = result.BarcodeFormat.ToString() });
    }

    // ------------------------------------------------------------------
    // Label batches
    // ------------------------------------------------------------------

    [HttpGet("labels")]
    [RequirePermission(PermissionNames.BarcodeRead)]
    public async Task<IActionResult> GetLabelBatches(CancellationToken ct) =>
        Ok(await db.LabelBatches.AsNoTracking().OrderByDescending(b => b.CreatedAt).ToListAsync(ct));

    [HttpGet("labels/{id:long}")]
    [RequirePermission(PermissionNames.BarcodeRead)]
    public async Task<IActionResult> GetLabelBatch(long id, CancellationToken ct)
    {
        var batch = await db.LabelBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        return batch is null
            ? NotFound(new ProblemDetails { Title = "Label batch not found.", Status = 404 })
            : Ok(batch);
    }

    [HttpPost("labels")]
    [RequirePermission(PermissionNames.BarcodeGenerate)]
    public async Task<IActionResult> CreateLabelBatch([FromBody] LabelBatchRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }
        if (req.Count <= 0)
        {
            return BadRequest(new ProblemDetails { Title = "Count must be greater than zero.", Status = 400 });
        }

        var batch = new LabelBatch
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            Count = req.Count,
            FileUrl = req.FileUrl.Trim(),
            CreatedBy = tenantContext.UserEmail
        };
        db.LabelBatches.Add(batch);
        await db.SaveChangesAsync(ct);
        return Ok(batch);
    }

    [HttpDelete("labels/{id:long}")]
    [RequirePermission(PermissionNames.BarcodeGenerate)]
    public async Task<IActionResult> DeleteLabelBatch(long id, CancellationToken ct)
    {
        var batch = await db.LabelBatches.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (batch is null)
        {
            return NotFound(new ProblemDetails { Title = "Label batch not found.", Status = 404 });
        }

        batch.IsDeleted = true;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<Dictionary<(BarcodeTargetType Type, long Id), string>> ResolveTargetNamesAsync(
        IReadOnlyList<BarcodeRecord> records,
        CancellationToken ct)
    {
        var names = new Dictionary<(BarcodeTargetType, long), string>();

        var itemIds = records.Where(r => r.TargetType == BarcodeTargetType.Item).Select(r => r.TargetId).Distinct().ToList();
        if (itemIds.Count > 0)
        {
            var items = await catalogDb.Items.AsNoTracking()
                .Where(i => itemIds.Contains(i.Id))
                .Select(i => new { i.Id, i.Name })
                .ToListAsync(ct);
            foreach (var item in items)
            {
                names[(BarcodeTargetType.Item, item.Id)] = item.Name;
            }
        }

        var assetIds = records.Where(r => r.TargetType == BarcodeTargetType.Asset).Select(r => r.TargetId).Distinct().ToList();
        if (assetIds.Count > 0)
        {
            var assets = await assetDb.Assets.AsNoTracking()
                .Where(a => assetIds.Contains(a.Id))
                .Select(a => new { a.Id, a.AssetTag })
                .ToListAsync(ct);
            foreach (var asset in assets)
            {
                names[(BarcodeTargetType.Asset, asset.Id)] = asset.AssetTag;
            }
        }

        var userIds = records.Where(r => r.TargetType == BarcodeTargetType.User).Select(r => r.TargetId).Distinct().ToList();
        if (userIds.Count > 0)
        {
            var users = await identityDb.Users.AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .Select(u => new { u.Id, u.FullName })
                .ToListAsync(ct);
            foreach (var user in users)
            {
                names[(BarcodeTargetType.User, user.Id)] = user.FullName;
            }
        }

        var locationIds = records.Where(r => r.TargetType == BarcodeTargetType.Location).Select(r => r.TargetId).Distinct().ToList();
        if (locationIds.Count > 0)
        {
            var locations = await orgDb.Locations.AsNoTracking()
                .Where(l => locationIds.Contains(l.Id))
                .Select(l => new { l.Id, l.Name })
                .ToListAsync(ct);
            foreach (var location in locations)
            {
                names[(BarcodeTargetType.Location, location.Id)] = location.Name;
            }
        }

        return names;
    }
}
