using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Audit;
using SupplyFlow.Modules.Identity.Domain;
using SupplyFlow.Modules.Identity.Infrastructure;
using SupplyFlow.Modules.Organization.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/users")]
[Authorize]
public sealed class UsersController(
    IdentityDbContext identityDb,
    OrganizationDbContext orgDb,
    UserManager<AppUser> userManager,
    ITenantContext tenantContext,
    IAuditWriter auditWriter) : ControllerBase
{
    public sealed record CreateUserRequest(
        string Email,
        string Password,
        string FullName,
        string EmployeeCode,
        long? OrganizationId,
        long? OrgUnitId,
        string? RoleName);

    public sealed record UpdateUserRequest(string FullName, string EmployeeCode, long? OrgUnitId, bool IsActive);
    public sealed record GrantUnitRoleRequest(long OrganizationId, long OrgUnitId, string RoleName);
    public sealed record ResetPasswordRequest(string NewPassword);

    // ------------------------------------------------------------------
    // Users
    // ------------------------------------------------------------------

    [HttpGet]
    [RequirePermission(PermissionNames.UsersManage)]
    public async Task<IActionResult> GetUsers([FromQuery] bool includeInactive = false, CancellationToken ct = default)
    {
        var query = identityDb.Users.AsNoTracking().AsQueryable();
        if (!tenantContext.IsPlatformAdmin && tenantContext.OrganizationId.HasValue)
        {
            query = query.Where(u => u.OrganizationId == tenantContext.OrganizationId.Value);
        }
        if (!includeInactive)
        {
            query = query.Where(u => u.IsActive);
        }

        var users = await query
            .OrderBy(u => u.FullName)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.EmployeeCode,
                u.OrganizationId,
                u.OrgUnitId,
                u.IsActive,
                u.CreatedAt
            })
            .ToListAsync(ct);

        var userIds = users.Select(u => u.Id).ToList();
        var unitRoles = await identityDb.UserUnitRoles.AsNoTracking()
            .Where(ur => ur.IsActive && userIds.Contains(ur.UserId))
            .ToListAsync(ct);

        var result = users.Select(u => new
        {
            u.Id,
            u.FullName,
            u.Email,
            u.EmployeeCode,
            u.OrganizationId,
            u.OrgUnitId,
            u.IsActive,
            u.CreatedAt,
            UnitRoles = unitRoles.Where(r => r.UserId == u.Id).Select(r => new { r.Id, r.OrganizationId, r.OrgUnitId, r.RoleName })
        });

        return Ok(result);
    }

    [HttpGet("directory")]
    public async Task<IActionResult> GetDirectory(CancellationToken ct)
    {
        var query = identityDb.Users.AsNoTracking().Where(u => u.IsActive);
        if (tenantContext.OrganizationId.HasValue)
        {
            query = query.Where(u => u.OrganizationId == tenantContext.OrganizationId.Value);
        }

        var list = await query
            .OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName, u.Email, u.OrgUnitId })
            .ToListAsync(ct);
        return Ok(list);
    }

    [HttpGet("roles")]
    [RequirePermission(PermissionNames.UsersManage)]
    public IActionResult GetRoles() => Ok(RoleNames.All);

    [HttpGet("{id:long}")]
    [RequirePermission(PermissionNames.UsersManage)]
    public async Task<IActionResult> GetUser(long id, CancellationToken ct)
    {
        var user = await identityDb.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return NotFound(new ProblemDetails { Title = "User not found.", Status = 404 });
        }
        if (!tenantContext.IsPlatformAdmin && tenantContext.OrganizationId.HasValue && user.OrganizationId != tenantContext.OrganizationId)
        {
            return Forbid();
        }

        var roles = await identityDb.UserUnitRoles.AsNoTracking()
            .Where(ur => ur.UserId == id && ur.IsActive)
            .ToListAsync(ct);

        return Ok(new
        {
            user.Id,
            user.FullName,
            user.Email,
            user.EmployeeCode,
            user.OrganizationId,
            user.OrgUnitId,
            user.IsActive,
            user.CreatedAt,
            UnitRoles = roles
        });
    }

    [HttpPost]
    [RequirePermission(PermissionNames.UsersManage)]
    public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest req, CancellationToken ct)
    {
        var orgId = req.OrganizationId ?? tenantContext.OrganizationId;
        if (!tenantContext.IsPlatformAdmin && orgId != tenantContext.OrganizationId)
        {
            return Forbid();
        }
        if (orgId.HasValue && !await orgDb.Organizations.AnyAsync(o => o.Id == orgId.Value, ct))
        {
            return NotFound(new ProblemDetails { Title = "Organization not found.", Status = 404 });
        }
        if (req.OrgUnitId.HasValue && !await orgDb.OrgUnits.AnyAsync(u => u.Id == req.OrgUnitId.Value, ct))
        {
            return NotFound(new ProblemDetails { Title = "Org unit not found.", Status = 404 });
        }
        if (!string.IsNullOrWhiteSpace(req.RoleName) && !RoleNames.All.Contains(req.RoleName))
        {
            return BadRequest(new ProblemDetails { Title = $"Unknown role '{req.RoleName}'.", Status = 400 });
        }
        if (await userManager.FindByEmailAsync(req.Email.Trim()) is not null)
        {
            return Conflict(new ProblemDetails { Title = "A user with this email already exists.", Status = 409 });
        }

        var user = new AppUser
        {
            UserName = req.Email.Trim(),
            Email = req.Email.Trim(),
            EmailConfirmed = true,
            FullName = req.FullName.Trim(),
            EmployeeCode = req.EmployeeCode.Trim().ToUpperInvariant(),
            OrganizationId = orgId,
            OrgUnitId = req.OrgUnitId,
            IsActive = true,
            CreatedBy = tenantContext.UserEmail
        };

        var result = await userManager.CreateAsync(user, req.Password);
        if (!result.Succeeded)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "User could not be created.",
                Detail = string.Join(" ", result.Errors.Select(e => e.Description)),
                Status = 400
            });
        }

        if (!string.IsNullOrWhiteSpace(req.RoleName))
        {
            await userManager.AddToRoleAsync(user, req.RoleName);
            if (orgId.HasValue && req.OrgUnitId.HasValue)
            {
                identityDb.UserUnitRoles.Add(new UserUnitRole
                {
                    UserId = user.Id,
                    OrganizationId = orgId.Value,
                    OrgUnitId = req.OrgUnitId.Value,
                    RoleName = req.RoleName,
                    GrantedBy = tenantContext.UserId,
                    CreatedBy = tenantContext.UserEmail
                });
                await identityDb.SaveChangesAsync(ct);
            }
        }

        await auditWriter.WriteAsync(orgId, tenantContext.UserId, tenantContext.UserEmail, "User.Created", "AppUser", user.Id.ToString(), $"Email={user.Email},Role={req.RoleName}", ct: ct);
        return CreatedAtAction(nameof(GetUser), new { id = user.Id }, new { user.Id, user.FullName, user.Email, user.EmployeeCode, user.OrganizationId, user.OrgUnitId, user.IsActive });
    }

    [HttpPut("{id:long}")]
    [RequirePermission(PermissionNames.UsersManage)]
    public async Task<IActionResult> UpdateUser(long id, [FromBody] UpdateUserRequest req, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null || user.IsDeleted)
        {
            return NotFound(new ProblemDetails { Title = "User not found.", Status = 404 });
        }
        if (!tenantContext.IsPlatformAdmin && tenantContext.OrganizationId.HasValue && user.OrganizationId != tenantContext.OrganizationId)
        {
            return Forbid();
        }
        if (req.OrgUnitId.HasValue && !await orgDb.OrgUnits.AnyAsync(u => u.Id == req.OrgUnitId.Value, ct))
        {
            return NotFound(new ProblemDetails { Title = "Org unit not found.", Status = 404 });
        }

        user.FullName = req.FullName.Trim();
        user.EmployeeCode = req.EmployeeCode.Trim().ToUpperInvariant();
        user.OrgUnitId = req.OrgUnitId;
        user.IsActive = req.IsActive;

        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "User could not be updated.",
                Detail = string.Join(" ", result.Errors.Select(e => e.Description)),
                Status = 400
            });
        }

        await auditWriter.WriteAsync(user.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "User.Updated", "AppUser", user.Id.ToString(), $"Name={user.FullName},Active={user.IsActive}", ct: ct);
        return Ok(new { user.Id, user.FullName, user.Email, user.EmployeeCode, user.OrganizationId, user.OrgUnitId, user.IsActive });
    }

    [HttpDelete("{id:long}")]
    [RequirePermission(PermissionNames.UsersManage)]
    public async Task<IActionResult> DeleteUser(long id, CancellationToken ct)
    {
        if (tenantContext.UserId == id)
        {
            return BadRequest(new ProblemDetails { Title = "You cannot delete your own account.", Status = 400 });
        }

        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null || user.IsDeleted)
        {
            return NotFound(new ProblemDetails { Title = "User not found.", Status = 404 });
        }
        if (!tenantContext.IsPlatformAdmin && tenantContext.OrganizationId.HasValue && user.OrganizationId != tenantContext.OrganizationId)
        {
            return Forbid();
        }

        user.IsDeleted = true;
        user.IsActive = false;
        await userManager.UpdateAsync(user);

        var unitRoles = await identityDb.UserUnitRoles.Where(ur => ur.UserId == id && ur.IsActive).ToListAsync(ct);
        foreach (var role in unitRoles)
        {
            role.IsActive = false;
            role.IsDeleted = true;
        }
        await identityDb.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(user.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "User.Deleted", "AppUser", user.Id.ToString(), $"Email={user.Email}", ct: ct);
        return NoContent();
    }

    [HttpPost("{id:long}/reset-password")]
    [RequirePermission(PermissionNames.UsersManage)]
    public async Task<IActionResult> ResetPassword(long id, [FromBody] ResetPasswordRequest req, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null || user.IsDeleted)
        {
            return NotFound(new ProblemDetails { Title = "User not found.", Status = 404 });
        }
        if (!tenantContext.IsPlatformAdmin && tenantContext.OrganizationId.HasValue && user.OrganizationId != tenantContext.OrganizationId)
        {
            return Forbid();
        }
        if (string.IsNullOrWhiteSpace(req.NewPassword) || req.NewPassword.Length < 8)
        {
            return BadRequest(new ProblemDetails { Title = "Password must be at least 8 characters.", Status = 400 });
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, req.NewPassword);
        if (!result.Succeeded)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Password could not be reset.",
                Detail = string.Join(" ", result.Errors.Select(e => e.Description)),
                Status = 400
            });
        }

        await auditWriter.WriteAsync(user.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "User.PasswordReset", "AppUser", user.Id.ToString(), ct: ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Unit-scoped roles
    // ------------------------------------------------------------------

    [HttpGet("{id:long}/unit-roles")]
    [RequirePermission(PermissionNames.UsersManage)]
    public async Task<IActionResult> GetUnitRoles(long id, CancellationToken ct) =>
        Ok(await identityDb.UserUnitRoles.AsNoTracking()
            .Where(ur => ur.UserId == id && ur.IsActive)
            .OrderBy(ur => ur.OrganizationId)
            .ThenBy(ur => ur.OrgUnitId)
            .ToListAsync(ct));

    [HttpPost("{id:long}/unit-roles")]
    [RequirePermission(PermissionNames.UsersManage)]
    public async Task<IActionResult> GrantUnitRole(long id, [FromBody] GrantUnitRoleRequest req, CancellationToken ct)
    {
        var user = await identityDb.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return NotFound(new ProblemDetails { Title = "User not found.", Status = 404 });
        }
        if (!tenantContext.IsPlatformAdmin && req.OrganizationId != tenantContext.OrganizationId)
        {
            return Forbid();
        }
        if (!RoleNames.All.Contains(req.RoleName))
        {
            return BadRequest(new ProblemDetails { Title = $"Unknown role '{req.RoleName}'.", Status = 400 });
        }
        if (!await orgDb.OrgUnits.AnyAsync(u => u.Id == req.OrgUnitId && u.OrganizationId == req.OrganizationId, ct))
        {
            return NotFound(new ProblemDetails { Title = "Org unit not found in organization.", Status = 404 });
        }
        if (await identityDb.UserUnitRoles.AnyAsync(ur => ur.UserId == id && ur.OrgUnitId == req.OrgUnitId && ur.RoleName == req.RoleName && ur.IsActive, ct))
        {
            return Conflict(new ProblemDetails { Title = "This role is already granted at that unit.", Status = 409 });
        }

        var role = new UserUnitRole
        {
            UserId = id,
            OrganizationId = req.OrganizationId,
            OrgUnitId = req.OrgUnitId,
            RoleName = req.RoleName,
            GrantedBy = tenantContext.UserId,
            CreatedBy = tenantContext.UserEmail
        };
        identityDb.UserUnitRoles.Add(role);
        await identityDb.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(req.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "User.UnitRoleGranted", "UserUnitRole", role.Id.ToString(), $"User={id},Unit={req.OrgUnitId},Role={req.RoleName}", ct: ct);
        return Ok(role);
    }

    [HttpDelete("{id:long}/unit-roles/{unitRoleId:long}")]
    [RequirePermission(PermissionNames.UsersManage)]
    public async Task<IActionResult> RevokeUnitRole(long id, long unitRoleId, CancellationToken ct)
    {
        var role = await identityDb.UserUnitRoles.FirstOrDefaultAsync(ur => ur.Id == unitRoleId && ur.UserId == id, ct);
        if (role is null)
        {
            return NotFound(new ProblemDetails { Title = "Unit role not found.", Status = 404 });
        }
        if (!tenantContext.IsPlatformAdmin && role.OrganizationId != tenantContext.OrganizationId)
        {
            return Forbid();
        }

        role.IsActive = false;
        role.IsDeleted = true;
        await identityDb.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(role.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "User.UnitRoleRevoked", "UserUnitRole", role.Id.ToString(), $"User={id},Role={role.RoleName}", ct: ct);
        return NoContent();
    }
}
