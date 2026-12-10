using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Catalog.Domain;
using SupplyFlow.Modules.Catalog.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/catalog")]
[Authorize]
public sealed class CatalogController(CatalogDbContext db, ITenantContext tenantContext) : ControllerBase
{
    public sealed record CreateItemRequest(long CategoryId, long UomId, string Name, string Sku, string Description, ItemKind ItemKind, decimal ReorderLevel);

    [HttpGet("items")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> GetItems([FromQuery] string? kind, CancellationToken ct)
    {
        var query = db.Items.AsNoTracking().AsQueryable();
        if (Enum.TryParse<ItemKind>(kind, true, out var parsedKind))
        {
            query = query.Where(i => i.ItemKind == parsedKind);
        }
        var items = await query.OrderBy(i => i.Name).ToListAsync(ct);
        return Ok(items);
    }

    [HttpPost("items")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> CreateItem([FromBody] CreateItemRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }

        var sku = req.Sku.Trim().ToUpperInvariant();
        if (await db.Items.AnyAsync(i => i.Sku == sku, ct))
        {
            return Conflict(new ProblemDetails { Title = "SKU already exists in organization.", Status = 409 });
        }

        var item = new Item
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            CategoryId = req.CategoryId,
            UomId = req.UomId,
            Name = req.Name.Trim(),
            Sku = sku,
            Description = req.Description.Trim(),
            ItemKind = req.ItemKind,
            ReorderLevel = req.ReorderLevel,
            CreatedBy = tenantContext.UserEmail
        };
        db.Items.Add(item);
        await db.SaveChangesAsync(ct);
        return Ok(item);
    }

    [HttpGet("categories")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> GetCategories(CancellationToken ct) =>
        Ok(await db.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync(ct));

    [HttpGet("uoms")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> GetUoms(CancellationToken ct) =>
        Ok(await db.UnitsOfMeasure.AsNoTracking().OrderBy(u => u.Name).ToListAsync(ct));

    [HttpGet("suppliers")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> GetSuppliers(CancellationToken ct) =>
        Ok(await db.Suppliers.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct));
}
