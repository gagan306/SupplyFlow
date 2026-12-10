using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SupplyFlow.Api.Security;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.Modules.Audit;
using SupplyFlow.Modules.Identity.Domain;
using SupplyFlow.Modules.Identity.Infrastructure;
using SupplyFlow.Modules.Organization.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(
    UserManager<AppUser> userManager,
    IdentityDbContext identityDb,
    OrganizationDbContext orgDb,
    JwtTokenService jwtService,
    IOptions<JwtOptions> jwtOptions,
    ITenantContext tenantContext,
    IAuditWriter auditWriter,
    IWebHostEnvironment env,
    IConfiguration configuration) : ControllerBase
{
    public sealed record LoginRequest(string Email, string Password);

    public sealed record UnitAccessDto(
        long OrganizationId,
        string OrganizationName,
        long OrgUnitId,
        string UnitName,
        string UnitCode,
        string UnitType,
        string Path,
        string RoleName);

    public sealed record AuthSessionDto(
        long UserId,
        string Email,
        string FullName,
        string EmployeeCode,
        long? OrganizationId,
        string? OrganizationName,
        long? ActiveOrgUnitId,
        string? ActiveUnitName,
        string? ActiveUnitPath,
        string? ActiveRole,
        IReadOnlyList<string> Roles,
        IReadOnlyList<string> Permissions,
        bool IsPlatformAdmin,
        IReadOnlyList<UnitAccessDto> UnitAccess,
        DateTime ExpiresAtUtc);

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthSessionDto>> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new ProblemDetails { Title = "Email and password are required.", Status = 400 });
        }

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null || user.IsDeleted || !user.IsActive)
        {
            return Unauthorized(new ProblemDetails { Title = "Invalid credentials.", Status = 401 });
        }

        var valid = await userManager.CheckPasswordAsync(user, request.Password);
        if (!valid)
        {
            await auditWriter.WriteAsync(user.OrganizationId, user.Id, request.Email, "Auth.LoginFailed", "AppUser", user.Id.ToString(), ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString(), ct: ct);
            return Unauthorized(new ProblemDetails { Title = "Invalid credentials.", Status = 401 });
        }

        var identityRoles = await userManager.GetRolesAsync(user);
        var unitRoles = await identityDb.UserUnitRoles.AsNoTracking()
            .Where(ur => ur.UserId == user.Id && ur.IsActive)
            .ToListAsync(ct);

        var allRoles = identityRoles
            .Concat(unitRoles.Select(ur => ur.RoleName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(r => r, StringComparer.Ordinal)
            .ToArray();

        var orgId = user.OrganizationId ?? unitRoles.FirstOrDefault()?.OrganizationId;
        var unitId = user.OrgUnitId ?? unitRoles.FirstOrDefault()?.OrgUnitId;

        var (accessToken, expiresAt) = jwtService.CreateAccessToken(user, orgId, unitId, allRoles);

        var refreshRaw = JwtTokenService.GenerateRefreshTokenRaw();
        identityDb.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = JwtTokenService.HashToken(refreshRaw),
            ExpiresAt = DateTime.UtcNow.AddDays(jwtOptions.Value.RefreshTokenDays),
            CreatedByIp = HttpContext.Connection.RemoteIpAddress?.ToString(),
            CreatedBy = user.Email ?? "auth"
        });
        await identityDb.SaveChangesAsync(ct);

        SetAuthCookies(accessToken, expiresAt, refreshRaw);

        await auditWriter.WriteAsync(
            orgId,
            user.Id,
            user.Email ?? user.UserName ?? "user",
            "Auth.LoginSucceeded",
            "AppUser",
            user.Id.ToString(),
            newValues: $"Role={allRoles.FirstOrDefault()}",
            ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            ct: ct);

        var session = await BuildSessionDtoAsync(user, orgId, unitId, allRoles, expiresAt, ct);
        return Ok(session);
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        if (Request.Cookies.TryGetValue(JwtTokenService.RefreshCookieName, out var refreshRaw) && !string.IsNullOrWhiteSpace(refreshRaw))
        {
            var hash = JwtTokenService.HashToken(refreshRaw);
            var existing = await identityDb.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
            if (existing is not null && existing.RevokedAt is null)
            {
                existing.RevokedAt = DateTime.UtcNow;
                await identityDb.SaveChangesAsync(ct);
            }
        }

        Response.Cookies.Delete(JwtTokenService.AccessCookieName);
        Response.Cookies.Delete(JwtTokenService.RefreshCookieName);

        await auditWriter.WriteAsync(
            tenantContext.OrganizationId,
            tenantContext.UserId,
            tenantContext.UserEmail,
            "Auth.Logout",
            "AppUser",
            tenantContext.UserId?.ToString() ?? "unknown",
            ct: ct);

        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<AuthSessionDto>> Me(CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue)
        {
            return Unauthorized();
        }

        var user = await identityDb.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == tenantContext.UserId.Value, ct);
        if (user is null)
        {
            return Unauthorized();
        }

        var session = await BuildSessionDtoAsync(
            user,
            tenantContext.OrganizationId,
            tenantContext.ActiveOrgUnitId,
            tenantContext.Roles,
            DateTime.UtcNow.AddMinutes(jwtOptions.Value.AccessTokenMinutes),
            ct);

        return Ok(session);
    }

    [HttpGet("demo-accounts")]
    [AllowAnonymous]
    public IActionResult GetDemoAccounts()
    {
        var allowDemo = env.IsDevelopment() ||
            string.Equals(configuration["SUPPLYFLOW_ALLOW_DEMO_SEED"], "true", StringComparison.OrdinalIgnoreCase);

        if (!allowDemo)
        {
            return NotFound();
        }

        return Ok(new[]
        {
            new { Role = "PlatformAdmin", Email = "platform@supplyflow.local", Scope = "Whole Installation", Hint = "Create orgs & inspect system" },
            new { Role = "OrganizationAdmin", Email = "orgadmin@horizon.local", Scope = "Nepal Horizon Logistics", Hint = "Unit tree, catalog & users" },
            new { Role = "UnitManager", Email = "manager.bagmati@horizon.local", Scope = "Bagmati Region (+ Branches below)", Hint = "Approve child supply requests" },
            new { Role = "StoreKeeper", Email = "store.pokhara@horizon.local", Scope = "Pokhara Branch Store", Hint = "Stock, barcode scan, loans, dispatch" },
            new { Role = "Staff", Email = "staff.ktm@horizon.local", Scope = "Kathmandu IT Dept", Hint = "Own loans & supply requests" },
            new { Role = "OrganizationAdmin (Tenant 2)", Email = "admin@everest.local", Scope = "Everest Care Network (Isolated)", Hint = "Verify tenant isolation" }
        });
    }

    private void SetAuthCookies(string accessToken, DateTime expiresAt, string refreshRaw)
    {
        var secure = !env.IsDevelopment() && Request.IsHttps;
        Response.Cookies.Append(JwtTokenService.AccessCookieName, accessToken, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = secure,
            Expires = expiresAt,
            Path = "/"
        });
        Response.Cookies.Append(JwtTokenService.RefreshCookieName, refreshRaw, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = secure,
            Expires = DateTime.UtcNow.AddDays(jwtOptions.Value.RefreshTokenDays),
            Path = "/api/v1/auth"
        });
    }

    private async Task<AuthSessionDto> BuildSessionDtoAsync(
        AppUser user,
        long? orgId,
        long? unitId,
        IReadOnlyList<string> roles,
        DateTime expiresAt,
        CancellationToken ct)
    {
        var orgs = await orgDb.Organizations.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(o => !o.IsDeleted)
            .ToDictionaryAsync(o => o.Id, o => o.Name, ct);

        var units = await orgDb.OrgUnits.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(u => !u.IsDeleted)
            .ToDictionaryAsync(u => u.Id, ct);

        var unitRoles = await identityDb.UserUnitRoles.AsNoTracking()
            .Where(ur => ur.UserId == user.Id && ur.IsActive)
            .ToListAsync(ct);

        var accessList = unitRoles.Select(ur =>
        {
            units.TryGetValue(ur.OrgUnitId, out var u);
            orgs.TryGetValue(ur.OrganizationId, out var oName);
            return new UnitAccessDto(
                ur.OrganizationId,
                oName ?? $"Org #{ur.OrganizationId}",
                ur.OrgUnitId,
                u?.Name ?? $"Unit #{ur.OrgUnitId}",
                u?.Code ?? "-",
                u?.UnitType.ToString() ?? "Branch",
                u?.Path ?? "/",
                ur.RoleName);
        }).ToList();

        string? orgName = orgId.HasValue && orgs.TryGetValue(orgId.Value, out var foundOrg) ? foundOrg : null;
        var activeUnit = unitId.HasValue && units.TryGetValue(unitId.Value, out var foundUnit) ? foundUnit : null;

        var isPlatformAdmin = roles.Contains("PlatformAdmin", StringComparer.OrdinalIgnoreCase);
        var permissions = SupplyFlow.BuildingBlocks.Domain.Security.PermissionNames.GetPermissionsForRoles(roles);

        return new AuthSessionDto(
            user.Id,
            user.Email ?? string.Empty,
            user.FullName,
            user.EmployeeCode,
            orgId,
            orgName,
            unitId,
            activeUnit?.Name,
            activeUnit?.Path,
            roles.FirstOrDefault(),
            roles,
            permissions,
            isPlatformAdmin,
            accessList,
            expiresAt);
    }
}
