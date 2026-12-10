using SupplyFlow.BuildingBlocks.Domain.Entities;

namespace SupplyFlow.Modules.Stock.Domain;

public enum StockMovementType
{
    Receive = 1,
    Issue = 2,
    TransferOut = 3,
    TransferIn = 4,
    Adjust = 5
}

public sealed class StockBalance : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long ItemId { get; set; }
    public long LocationId { get; set; }
    public decimal Quantity { get; set; }
    public decimal ReservedQty { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public decimal AvailableQty => Quantity - ReservedQty;
}

public sealed class StockMovement : BaseEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long ItemId { get; set; }
    public long LocationId { get; set; }
    public StockMovementType MovementType { get; set; }
    public decimal Quantity { get; set; }
    public string ReferenceType { get; set; } = string.Empty;
    public long? ReferenceId { get; set; }
    public string Note { get; set; } = string.Empty;
}

public sealed class GoodsReceipt : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long LocationId { get; set; }
    public long SupplierId { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
    public long ReceivedBy { get; set; }
}

public sealed class GoodsReceiptLine : BaseEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long ReceiptId { get; set; }
    public long ItemId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
}
