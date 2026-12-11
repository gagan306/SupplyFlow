namespace SupplyFlow.BuildingBlocks.Application.Auditing;

// Captures row-level changes made through any module DbContext. The API host drains the
// collector at the end of the request and persists the entries through the Audit module,
// so BuildingBlocks never needs a reference to the Audit schema.

public sealed record AuditEntry(
    long? OrganizationId,
    long? UserId,
    string ActorEmail,
    string Action,
    string EntityType,
    string EntityId,
    string? OldValues,
    string? NewValues,
    string? IpAddress,
    DateTime CreatedAtUtc);

public interface IAuditCollector
{
    void Add(AuditEntry entry);

    IReadOnlyList<AuditEntry> Drain();
}
