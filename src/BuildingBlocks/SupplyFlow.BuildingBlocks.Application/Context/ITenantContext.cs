namespace SupplyFlow.BuildingBlocks.Application.Context;

public interface ITenantContext
{
    bool IsAuthenticated { get; }
    long? UserId { get; }
    string UserEmail { get; }
    string FullName { get; }
    long? OrganizationId { get; }
    long? ActiveOrgUnitId { get; }
    string? ActiveOrgUnitPath { get; }
    string? ActiveRole { get; }
    IReadOnlyList<string> Roles { get; }
    IReadOnlyList<string> Permissions { get; }
    IReadOnlyList<long> ScopedUnitIds { get; }
    bool IsPlatformAdmin { get; }
    bool HasPermission(string permission);
}
