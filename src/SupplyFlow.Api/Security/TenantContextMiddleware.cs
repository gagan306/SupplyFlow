using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Identity.Infrastructure;
using SupplyFlow.Modules.Organization.Infrastructure;

namespace SupplyFlow.Api.Security;

public sealed class TenantContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext httpContext,
        MutableTenantContext tenantContext,
        IdentityDbContext identityDb,
        OrganizationDbContext orgDb)
    {
        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            var idClaim = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (long.TryParse(idClaim, out var userId))
            {
                var user = await identityDb.Users.AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, httpContext.RequestAborted);

                if (user is not null)
                {
                    var identityRoles = await (
                        from ur in identityDb.UserRoles
                        join r in identityDb.Roles on ur.RoleId equals r.Id
                        where ur.UserId == userId
                        select r.Name ?? string.Empty
                    ).ToListAsync(httpContext.RequestAborted);

                    var unitRoles = await identityDb.UserUnitRoles.AsNoTracking()
                        .Where(ur => ur.UserId == userId && ur.IsActive)
                        .ToListAsync(httpContext.RequestAborted);

                    var isPlatformAdmin = identityRoles.Contains(RoleNames.PlatformAdmin, StringComparer.OrdinalIgnoreCase);

                    long? resolvedOrgId = user.OrganizationId ?? unitRoles.FirstOrDefault()?.OrganizationId;
                    long? resolvedUnitId = user.OrgUnitId ?? unitRoles.FirstOrDefault()?.OrgUnitId;

                    if (httpContext.Request.Headers.TryGetValue("X-Organization-Id", out var orgHeader) &&
                        long.TryParse(orgHeader, out var requestedOrgId))
                    {
                        if (isPlatformAdmin || unitRoles.Any(ur => ur.OrganizationId == requestedOrgId))
                        {
                            resolvedOrgId = requestedOrgId;
                        }
                    }

                    if (httpContext.Request.Headers.TryGetValue("X-Unit-Id", out var unitHeader) &&
                        long.TryParse(unitHeader, out var requestedUnitId))
                    {
                        if (isPlatformAdmin || unitRoles.Any(ur => ur.OrgUnitId == requestedUnitId))
                        {
                            resolvedUnitId = requestedUnitId;
                        }
                    }

                    string? activePath = null;
                    IReadOnlyList<long> scopedUnitIds = [];

                    if (resolvedOrgId.HasValue)
                    {
                        var orgUnits = await orgDb.OrgUnits.IgnoreQueryFilters()
                            .AsNoTracking()
                            .Where(u => !u.IsDeleted && u.OrganizationId == resolvedOrgId.Value)
                            .Select(u => new { u.Id, u.Path })
                            .ToListAsync(httpContext.RequestAborted);

                        if (resolvedUnitId.HasValue)
                        {
                            activePath = orgUnits.FirstOrDefault(u => u.Id == resolvedUnitId.Value)?.Path;
                        }

                        if (!string.IsNullOrWhiteSpace(activePath))
                        {
                            scopedUnitIds = orgUnits
                                .Where(u => u.Path.StartsWith(activePath, StringComparison.Ordinal))
                                .Select(u => u.Id)
                                .ToArray();
                        }
                        else if (isPlatformAdmin)
                        {
                            scopedUnitIds = orgUnits.Select(u => u.Id).ToArray();
                        }
                    }

                    var effectiveRoles = new HashSet<string>(identityRoles, StringComparer.OrdinalIgnoreCase);
                    foreach (var ur in unitRoles.Where(r => !resolvedOrgId.HasValue || r.OrganizationId == resolvedOrgId.Value))
                    {
                        effectiveRoles.Add(ur.RoleName);
                    }

                    var roleList = effectiveRoles.OrderBy(r => r, StringComparer.Ordinal).ToArray();
                    var permissions = PermissionNames.GetPermissionsForRoles(roleList);
                    var activeRole = roleList.FirstOrDefault();

                    tenantContext.SetContext(
                        user.Id,
                        user.Email ?? user.UserName ?? string.Empty,
                        user.FullName,
                        resolvedOrgId,
                        resolvedUnitId,
                        activePath,
                        activeRole,
                        roleList,
                        permissions,
                        scopedUnitIds,
                        isPlatformAdmin);
                }
            }
        }

        await next(httpContext);
    }
}
