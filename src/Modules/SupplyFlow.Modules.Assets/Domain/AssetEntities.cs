using SupplyFlow.BuildingBlocks.Domain.Entities;

namespace SupplyFlow.Modules.Assets.Domain;

public enum AssetStatus
{
    Available = 1,
    CheckedOut = 2,
    InTransit = 3,
    Maintenance = 4,
    Lost = 5,
    Retired = 6
}

public enum AssetCondition
{
    New = 1,
    Good = 2,
    Fair = 3,
    Poor = 4,
    Damaged = 5
}

public sealed class Asset : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long ItemId { get; set; }
    public string AssetTag { get; set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;
    public long LocationId { get; set; }
    public AssetStatus Status { get; set; } = AssetStatus.Available;
    public AssetCondition Condition { get; set; } = AssetCondition.New;
    public DateOnly? PurchaseDate { get; set; }
    public decimal? PurchaseCost { get; set; }
    public DateOnly? WarrantyUntil { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class MaintenanceLog : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long AssetId { get; set; }
    public string MaintenanceType { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Cost { get; set; }
    public DateTime PerformedAt { get; set; } = DateTime.UtcNow;
    public DateOnly? NextDueAt { get; set; }
    public long PerformedBy { get; set; }
}

public sealed class AssetStatusHistory : BaseEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long AssetId { get; set; }
    public AssetStatus FromStatus { get; set; }
    public AssetStatus ToStatus { get; set; }
    public string Reason { get; set; } = string.Empty;
    public long ChangedBy { get; set; }
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
}
