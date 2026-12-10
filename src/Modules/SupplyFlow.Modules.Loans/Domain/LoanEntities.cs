using SupplyFlow.BuildingBlocks.Domain.Entities;

namespace SupplyFlow.Modules.Loans.Domain;

public enum LoanStatus
{
    Open = 1,
    Returned = 2,
    Overdue = 3,
    Lost = 4
}

public enum ReservationStatus
{
    Pending = 1,
    Confirmed = 2,
    Cancelled = 3,
    Fulfilled = 4
}

public sealed class Loan : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long AssetId { get; set; }
    public long BorrowerUserId { get; set; }
    public long IssuedBy { get; set; }
    public DateTime IssuedAt { get; set; } = DateTime.UtcNow;
    public DateTime DueAt { get; set; }
    public DateTime? ReturnedAt { get; set; }
    public long? ReceivedBy { get; set; }
    public string ConditionOut { get; set; } = "Good";
    public string? ConditionIn { get; set; }
    public LoanStatus Status { get; set; } = LoanStatus.Open;
    public string Note { get; set; } = string.Empty;
}

public sealed class Reservation : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long AssetId { get; set; }
    public long UserId { get; set; }
    public DateTime FromDate { get; set; }
    public DateTime ToDate { get; set; }
    public ReservationStatus Status { get; set; } = ReservationStatus.Pending;
}
