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

    [HttpGet("codes")]
    [RequirePermission(PermissionNames.BarcodeRead)]
    public async Task<IActionResult> GetCodes(CancellationToken ct)
    {
        var list = await db.Barcodes.AsNoTracking().OrderByDescending(b => b.GeneratedAt).ToListAsync(ct);
        return Ok(list);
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
}
