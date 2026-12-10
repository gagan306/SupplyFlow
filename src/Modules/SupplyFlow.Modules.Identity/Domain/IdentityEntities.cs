using Microsoft.AspNetCore.Identity;
using SupplyFlow.BuildingBlocks.Domain.Entities;

namespace SupplyFlow.Modules.Identity.Domain;

public sealed class AppUser : IdentityUser<long>
{
    public string FullName { get; set; } = string.Empty;
    public string EmployeeCode { get; set; } = string.Empty;
    public long? OrganizationId { get; set; }
    public long? OrgUnitId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = "system";
    public DateTime? UpdatedAt { get; set; }
    public bool IsDeleted { get; set; }
}

public sealed class AppRole : IdentityRole<long>
{
    public string Description { get; set; } = string.Empty;
}

public sealed class UserUnitRole : AuditableEntity
{
    public long UserId { get; set; }
    public long OrganizationId { get; set; }
    public long OrgUnitId { get; set; }
    public string RoleName { get; set; } = string.Empty;
    public long? GrantedBy { get; set; }
    public DateTime GrantedAt { get; set; } = DateTime.UtcNow;
    public bool IsActive { get; set; } = true;
}

public sealed class RefreshToken : BaseEntity
{
    public long UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? CreatedByIp { get; set; }

    public bool IsActive => RevokedAt is null && ExpiresAt > DateTime.UtcNow;
}
