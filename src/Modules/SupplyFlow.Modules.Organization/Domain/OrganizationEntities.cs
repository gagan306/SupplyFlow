using SupplyFlow.BuildingBlocks.Domain.Entities;

namespace SupplyFlow.Modules.Organization.Domain;

public enum OrgUnitType
{
    HeadOffice = 1,
    Region = 2,
    Branch = 3,
    Department = 4
}

public enum LocationType
{
    CentralStore = 1,
    BranchStore = 2,
    Office = 3,
    Lab = 4,
    Warehouse = 5
}

public sealed class OrganizationEntity : AuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class OrgUnit : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long? ParentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public OrgUnitType UnitType { get; set; }
    public string Path { get; set; } = "/";
    public int Depth { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Location : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long OrgUnitId { get; set; }
    public string Name { get; set; } = string.Empty;
    public LocationType LocationType { get; set; }
    public string Address { get; set; } = string.Empty;
    public bool IsStore { get; set; }
    public bool IsActive { get; set; } = true;
}
