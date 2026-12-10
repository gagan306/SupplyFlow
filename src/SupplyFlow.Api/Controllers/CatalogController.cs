using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Audit;
using SupplyFlow.Modules.Catalog.Domain;
using SupplyFlow.Modules.Catalog.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/catalog")]
[Authorize]
public sealed class CatalogController(
    CatalogDbContext db,
    ITenantContext tenantContext,
    IAuditWriter auditWriter) : ControllerBase
{
    public sealed record CreateItemRequest(long CategoryId, long UomId, string Name, string Sku, string Description, ItemKind ItemKind, decimal ReorderLevel);
    public sealed record UpdateItemRequest(long CategoryId, long UomId, string Name, string Sku, string Description, ItemKind ItemKind, decimal ReorderLevel, string? ImageUrl, bool IsActive);
    public sealed record CategoryRequest(long? ParentId, string Name);
    public sealed record UomRequest(string Name, string Symbol);
    public sealed record SupplierRequest(string Name, string ContactName, string Phone, string Email, string Address, bool IsActive);
    public sealed record ExternalCodeRequest(string Code);

    // ------------------------------------------------------------------
    // Items
    // ------------------------------------------------------------------

    [HttpGet("items")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> GetItems([FromQuery] string? kind, [FromQuery] bool includeInactive = false, CancellationToken ct = default)
    {
        var query = db.Items.AsNoTracking().AsQueryable();
        if (!includeInactive)
        {
            query = query.Where(i => i.IsActive);
        }
        if (Enum.TryParse<ItemKind>(kind, true, out var parsedKind))
        {
            query = query.Where(i => i.ItemKind == parsedKind);
        }
        var items = await query.OrderBy(i => i.Name).ToListAsync(ct);
        return Ok(items);
    }

    [HttpGet("items/{id:long}")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> GetItem(long id, CancellationToken ct)
    {
        var item = await db.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        return item is null
            ? NotFound(new ProblemDetails { Title = "Item not found.", Status = 404 })
            : Ok(item);
    }

    [HttpPost("items")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> CreateItem([FromBody] CreateItemRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }

        var validation = await ValidateItemLookupsAsync(req.CategoryId, req.UomId, ct);
        if (validation is not null) return validation;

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

        await auditWriter.WriteAsync(item.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Catalog.ItemCreated", "Item", item.Id.ToString(), $"Sku={item.Sku},Name={item.Name}", ct: ct);
        return CreatedAtAction(nameof(GetItem), new { id = item.Id }, item);
    }

    [HttpPut("items/{id:long}")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> UpdateItem(long id, [FromBody] UpdateItemRequest req, CancellationToken ct)
    {
        var item = await db.Items.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null)
        {
            return NotFound(new ProblemDetails { Title = "Item not found.", Status = 404 });
        }

        var validation = await ValidateItemLookupsAsync(req.CategoryId, req.UomId, ct);
        if (validation is not null) return validation;

        var sku = req.Sku.Trim().ToUpperInvariant();
        if (await db.Items.AnyAsync(i => i.Sku == sku && i.Id != id, ct))
        {
            return Conflict(new ProblemDetails { Title = "SKU already exists in organization.", Status = 409 });
        }

        var oldSku = item.Sku;
        item.CategoryId = req.CategoryId;
        item.UomId = req.UomId;
        item.Name = req.Name.Trim();
        item.Sku = sku;
        item.Description = req.Description.Trim();
        item.ItemKind = req.ItemKind;
        item.ReorderLevel = req.ReorderLevel;
        item.ImageUrl = string.IsNullOrWhiteSpace(req.ImageUrl) ? null : req.ImageUrl.Trim();
        item.IsActive = req.IsActive;
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(item.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Catalog.ItemUpdated", "Item", item.Id.ToString(), $"Sku={item.Sku},Active={item.IsActive}", $"Sku={oldSku}", ct: ct);
        return Ok(item);
    }

    [HttpDelete("items/{id:long}")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> DeleteItem(long id, CancellationToken ct)
    {
        var item = await db.Items.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null)
        {
            return NotFound(new ProblemDetails { Title = "Item not found.", Status = 404 });
        }

        item.IsDeleted = true;
        item.IsActive = false;
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(item.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Catalog.ItemDeleted", "Item", item.Id.ToString(), $"Sku={item.Sku}", ct: ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Categories
    // ------------------------------------------------------------------

    [HttpGet("categories")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> GetCategories(CancellationToken ct) =>
        Ok(await db.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync(ct));

    [HttpGet("categories/{id:long}")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> GetCategory(long id, CancellationToken ct)
    {
        var category = await db.Categories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        return category is null
            ? NotFound(new ProblemDetails { Title = "Category not found.", Status = 404 })
            : Ok(category);
    }

    [HttpPost("categories")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> CreateCategory([FromBody] CategoryRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }
        if (req.ParentId.HasValue && !await db.Categories.AnyAsync(c => c.Id == req.ParentId.Value, ct))
        {
            return NotFound(new ProblemDetails { Title = "Parent category not found.", Status = 404 });
        }

        var category = new Category
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            ParentId = req.ParentId,
            Name = req.Name.Trim(),
            CreatedBy = tenantContext.UserEmail
        };
        db.Categories.Add(category);
        await db.SaveChangesAsync(ct);
        return Ok(category);
    }

    [HttpPut("categories/{id:long}")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> UpdateCategory(long id, [FromBody] CategoryRequest req, CancellationToken ct)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category is null)
        {
            return NotFound(new ProblemDetails { Title = "Category not found.", Status = 404 });
        }
        if (req.ParentId == id)
        {
            return BadRequest(new ProblemDetails { Title = "A category cannot be its own parent.", Status = 400 });
        }
        if (req.ParentId.HasValue && !await db.Categories.AnyAsync(c => c.Id == req.ParentId.Value, ct))
        {
            return NotFound(new ProblemDetails { Title = "Parent category not found.", Status = 404 });
        }

        category.ParentId = req.ParentId;
        category.Name = req.Name.Trim();
        await db.SaveChangesAsync(ct);
        return Ok(category);
    }

    [HttpDelete("categories/{id:long}")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> DeleteCategory(long id, CancellationToken ct)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category is null)
        {
            return NotFound(new ProblemDetails { Title = "Category not found.", Status = 404 });
        }
        if (await db.Categories.AnyAsync(c => c.ParentId == id, ct))
        {
            return Conflict(new ProblemDetails { Title = "Move or remove child categories first.", Status = 409 });
        }
        if (await db.Items.AnyAsync(i => i.CategoryId == id, ct))
        {
            return Conflict(new ProblemDetails { Title = "Category is used by items.", Status = 409 });
        }

        category.IsDeleted = true;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Units of measure
    // ------------------------------------------------------------------

    [HttpGet("uoms")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> GetUoms(CancellationToken ct) =>
        Ok(await db.UnitsOfMeasure.AsNoTracking().OrderBy(u => u.Name).ToListAsync(ct));

    [HttpGet("uoms/{id:long}")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> GetUom(long id, CancellationToken ct)
    {
        var uom = await db.UnitsOfMeasure.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);
        return uom is null
            ? NotFound(new ProblemDetails { Title = "Unit of measure not found.", Status = 404 })
            : Ok(uom);
    }

    [HttpPost("uoms")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> CreateUom([FromBody] UomRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }
        var symbol = req.Symbol.Trim().ToUpperInvariant();
        if (await db.UnitsOfMeasure.AnyAsync(u => u.Symbol == symbol, ct))
        {
            return Conflict(new ProblemDetails { Title = "Unit symbol already exists.", Status = 409 });
        }

        var uom = new UnitOfMeasure
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            Name = req.Name.Trim(),
            Symbol = symbol,
            CreatedBy = tenantContext.UserEmail
        };
        db.UnitsOfMeasure.Add(uom);
        await db.SaveChangesAsync(ct);
        return Ok(uom);
    }

    [HttpPut("uoms/{id:long}")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> UpdateUom(long id, [FromBody] UomRequest req, CancellationToken ct)
    {
        var uom = await db.UnitsOfMeasure.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (uom is null)
        {
            return NotFound(new ProblemDetails { Title = "Unit of measure not found.", Status = 404 });
        }
        var symbol = req.Symbol.Trim().ToUpperInvariant();
        if (await db.UnitsOfMeasure.AnyAsync(u => u.Symbol == symbol && u.Id != id, ct))
        {
            return Conflict(new ProblemDetails { Title = "Unit symbol already exists.", Status = 409 });
        }

        uom.Name = req.Name.Trim();
        uom.Symbol = symbol;
        await db.SaveChangesAsync(ct);
        return Ok(uom);
    }

    [HttpDelete("uoms/{id:long}")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> DeleteUom(long id, CancellationToken ct)
    {
        var uom = await db.UnitsOfMeasure.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (uom is null)
        {
            return NotFound(new ProblemDetails { Title = "Unit of measure not found.", Status = 404 });
        }
        if (await db.Items.AnyAsync(i => i.UomId == id, ct))
        {
            return Conflict(new ProblemDetails { Title = "Unit of measure is used by items.", Status = 409 });
        }

        uom.IsDeleted = true;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Suppliers
    // ------------------------------------------------------------------

    [HttpGet("suppliers")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> GetSuppliers(CancellationToken ct) =>
        Ok(await db.Suppliers.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct));

    [HttpGet("suppliers/{id:long}")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> GetSupplier(long id, CancellationToken ct)
    {
        var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        return supplier is null
            ? NotFound(new ProblemDetails { Title = "Supplier not found.", Status = 404 })
            : Ok(supplier);
    }

    [HttpPost("suppliers")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> CreateSupplier([FromBody] SupplierRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }

        var supplier = new Supplier
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            Name = req.Name.Trim(),
            ContactName = req.ContactName.Trim(),
            Phone = req.Phone.Trim(),
            Email = req.Email.Trim(),
            Address = req.Address.Trim(),
            IsActive = req.IsActive,
            CreatedBy = tenantContext.UserEmail
        };
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(ct);
        return Ok(supplier);
    }

    [HttpPut("suppliers/{id:long}")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> UpdateSupplier(long id, [FromBody] SupplierRequest req, CancellationToken ct)
    {
        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (supplier is null)
        {
            return NotFound(new ProblemDetails { Title = "Supplier not found.", Status = 404 });
        }

        supplier.Name = req.Name.Trim();
        supplier.ContactName = req.ContactName.Trim();
        supplier.Phone = req.Phone.Trim();
        supplier.Email = req.Email.Trim();
        supplier.Address = req.Address.Trim();
        supplier.IsActive = req.IsActive;
        await db.SaveChangesAsync(ct);
        return Ok(supplier);
    }

    [HttpDelete("suppliers/{id:long}")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> DeleteSupplier(long id, CancellationToken ct)
    {
        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (supplier is null)
        {
            return NotFound(new ProblemDetails { Title = "Supplier not found.", Status = 404 });
        }

        supplier.IsDeleted = true;
        supplier.IsActive = false;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Item external codes
    // ------------------------------------------------------------------

    [HttpGet("items/{itemId:long}/external-codes")]
    [RequirePermission(PermissionNames.CatalogRead)]
    public async Task<IActionResult> GetExternalCodes(long itemId, CancellationToken ct) =>
        Ok(await db.ItemExternalCodes.AsNoTracking()
            .Where(c => c.ItemId == itemId)
            .OrderBy(c => c.Code)
            .ToListAsync(ct));

    [HttpPost("items/{itemId:long}/external-codes")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> AddExternalCode(long itemId, [FromBody] ExternalCodeRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }
        if (!await db.Items.AnyAsync(i => i.Id == itemId, ct))
        {
            return NotFound(new ProblemDetails { Title = "Item not found.", Status = 404 });
        }

        var code = req.Code.Trim();
        if (await db.ItemExternalCodes.AnyAsync(c => c.Code == code, ct))
        {
            return Conflict(new ProblemDetails { Title = "External code already exists.", Status = 409 });
        }

        var entity = new ItemExternalCode
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            ItemId = itemId,
            Code = code,
            CreatedBy = tenantContext.UserEmail
        };
        db.ItemExternalCodes.Add(entity);
        await db.SaveChangesAsync(ct);
        return Ok(entity);
    }

    [HttpDelete("external-codes/{id:long}")]
    [RequirePermission(PermissionNames.CatalogManage)]
    public async Task<IActionResult> DeleteExternalCode(long id, CancellationToken ct)
    {
        var entity = await db.ItemExternalCodes.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entity is null)
        {
            return NotFound(new ProblemDetails { Title = "External code not found.", Status = 404 });
        }

        entity.IsDeleted = true;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private async Task<IActionResult?> ValidateItemLookupsAsync(long categoryId, long uomId, CancellationToken ct)
    {
        if (!await db.Categories.AnyAsync(c => c.Id == categoryId, ct))
        {
            return NotFound(new ProblemDetails { Title = "Category not found.", Status = 404 });
        }
        if (!await db.UnitsOfMeasure.AnyAsync(u => u.Id == uomId, ct))
        {
            return NotFound(new ProblemDetails { Title = "Unit of measure not found.", Status = 404 });
        }
        return null;
    }
}
