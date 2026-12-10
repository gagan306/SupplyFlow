using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Barcode.Domain;
using SupplyFlow.Modules.Barcode.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/barcode")]
[Authorize]
public sealed class BarcodeController(BarcodeDbContext db, ITenantContext tenantContext) : ControllerBase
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
}
