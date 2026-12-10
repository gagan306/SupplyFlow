using SupplyFlow.BuildingBlocks.Domain.Entities;

namespace SupplyFlow.Modules.Catalog.Domain;

public enum ItemKind
{
    Consumable = 1,
    Reusable = 2
}

public sealed class Category : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long? ParentId { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class UnitOfMeasure : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Symbol { get; set; } = string.Empty;
}

public sealed class Item : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long CategoryId { get; set; }
    public long UomId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public ItemKind ItemKind { get; set; }
    public decimal ReorderLevel { get; set; }
    public string? ImageUrl { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Supplier : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ContactName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class ItemExternalCode : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long ItemId { get; set; }
    public string Code { get; set; } = string.Empty;
}
