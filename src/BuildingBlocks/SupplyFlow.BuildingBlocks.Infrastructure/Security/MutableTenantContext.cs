using SupplyFlow.BuildingBlocks.Application.Context;

namespace SupplyFlow.BuildingBlocks.Infrastructure.Security;

public sealed class MutableTenantContext : ITenantContext
{
    public bool IsAuthenticated { get; private set; }
    public long? UserId { get; private set; }
    public string UserEmail { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public long? OrganizationId { get; private set; }
    public long? ActiveOrgUnitId { get; private set; }
    public string? ActiveOrgUnitPath { get; private set; }
    public string? ActiveRole { get; private set; }
    public IReadOnlyList<string> Roles { get; private set; } = [];
    public IReadOnlyList<string> Permissions { get; private set; } = [];
    public IReadOnlyList<long> ScopedUnitIds { get; private set; } = [];
    public bool IsPlatformAdmin { get; private set; }

    public bool HasPermission(string permission) =>
        Permissions.Contains(permission, StringComparer.OrdinalIgnoreCase);

    public void SetContext(
        long? userId,
        string userEmail,
        string fullName,
        long? organizationId,
        long? activeOrgUnitId,
        string? activeOrgUnitPath,
        string? activeRole,
        IReadOnlyList<string> roles,
        IReadOnlyList<string> permissions,
        IReadOnlyList<long> scopedUnitIds,
        bool isPlatformAdmin)
    {
        IsAuthenticated = userId.HasValue;
        UserId = userId;
        UserEmail = userEmail;
        FullName = fullName;
        OrganizationId = organizationId;
        ActiveOrgUnitId = activeOrgUnitId;
        ActiveOrgUnitPath = activeOrgUnitPath;
        ActiveRole = activeRole;
        Roles = roles;
        Permissions = permissions;
        ScopedUnitIds = scopedUnitIds;
        IsPlatformAdmin = isPlatformAdmin;
    }

    public void SetSystemMigrationScope(long? organizationId = null)
    {
        IsAuthenticated = false;
        UserId = null;
        UserEmail = "system-seed";
        FullName = "System Seeder";
        OrganizationId = organizationId;
        IsPlatformAdmin = organizationId is null;
    }
}
