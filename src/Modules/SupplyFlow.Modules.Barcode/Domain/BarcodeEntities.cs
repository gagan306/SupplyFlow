using SupplyFlow.BuildingBlocks.Domain.Entities;

namespace SupplyFlow.Modules.Barcode.Domain;

public enum BarcodeSymbology
{
    QR = 1,
    Code128 = 2
}

public enum BarcodeTargetType
{
    Item = 1,
    Asset = 2,
    User = 3,
    Location = 4
}

public sealed class BarcodeRecord : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public string Code { get; set; } = string.Empty;
    public BarcodeSymbology Symbology { get; set; }
    public BarcodeTargetType TargetType { get; set; }
    public long TargetId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PrintedAt { get; set; }
}

public sealed class LabelBatch : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public int Count { get; set; }
    public string FileUrl { get; set; } = string.Empty;
}
