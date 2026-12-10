using SupplyFlow.BuildingBlocks.Domain.Entities;

namespace SupplyFlow.Modules.Requests.Domain;

public enum RequestPriority
{
    Low = 1,
    Normal = 2,
    High = 3,
    Urgent = 4
}

public enum SupplyRequestStatus
{
    Draft = 1,
    Submitted = 2,
    Approved = 3,
    PartiallyApproved = 4,
    Rejected = 5,
    Escalated = 6,
    Dispatched = 7,
    Received = 8,
    Closed = 9,
    Cancelled = 10
}

public enum ApprovalDecision
{
    Approved = 1,
    Partial = 2,
    Rejected = 3,
    Escalated = 4
}

public enum ShipmentStatus
{
    Preparing = 1,
    Dispatched = 2,
    Received = 3,
    Discrepancy = 4
}

public sealed class SupplyRequest : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public string RequestNumber { get; set; } = string.Empty;
    public long RequestingUnitId { get; set; }
    public long SupplyingUnitId { get; set; }
    public long? ParentRequestId { get; set; }
    public long RequestedBy { get; set; }
    public RequestPriority Priority { get; set; } = RequestPriority.Normal;
    public SupplyRequestStatus Status { get; set; } = SupplyRequestStatus.Draft;
    public string Reason { get; set; } = string.Empty;
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
}

public sealed class SupplyRequestLine : BaseEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long RequestId { get; set; }
    public long ItemId { get; set; }
    public decimal RequestedQty { get; set; }
    public decimal ApprovedQty { get; set; }
    public decimal DispatchedQty { get; set; }
    public decimal ReceivedQty { get; set; }
    public string Note { get; set; } = string.Empty;
}

public sealed class RequestApproval : BaseEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long RequestId { get; set; }
    public long ApproverId { get; set; }
    public ApprovalDecision Decision { get; set; }
    public string Comment { get; set; } = string.Empty;
    public DateTime DecidedAt { get; set; } = DateTime.UtcNow;
}

public sealed class Shipment : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long RequestId { get; set; }
    public long FromLocationId { get; set; }
    public long ToLocationId { get; set; }
    public ShipmentStatus Status { get; set; } = ShipmentStatus.Preparing;
    public long? DispatchedBy { get; set; }
    public DateTime? DispatchedAt { get; set; }
    public long? ReceivedBy { get; set; }
    public DateTime? ReceivedAt { get; set; }
}

public sealed class ShipmentLine : BaseEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long ShipmentId { get; set; }
    public long ItemId { get; set; }
    public long? AssetId { get; set; }
    public decimal Quantity { get; set; }
}
