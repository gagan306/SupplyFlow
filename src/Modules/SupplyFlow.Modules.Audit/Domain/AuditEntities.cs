using SupplyFlow.BuildingBlocks.Domain.Entities;

namespace SupplyFlow.Modules.Audit.Domain;

public sealed class AuditLog : BaseEntity
{
    public long? OrganizationId { get; set; }
    public long? UserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }
    public string? IpAddress { get; set; }
}

public sealed class OutboxMessage : BaseEntity
{
    public long? OrganizationId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public DateTime? ProcessedAt { get; set; }
}
