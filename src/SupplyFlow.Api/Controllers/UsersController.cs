using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Identity.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/users")]
[Authorize]
public sealed class UsersController(IdentityDbContext identityDb, ITenantContext tenantContext) : ControllerBase
{
    [HttpGet]
    [RequirePermission(PermissionNames.UsersManage)]
    public async Task<IActionResult> GetUsers(CancellationToken ct)
    {
        var query = identityDb.Users.AsNoTracking().AsQueryable();
        if (!tenantContext.IsPlatformAdmin && tenantContext.OrganizationId.HasValue)
        {
            query = query.Where(u => u.OrganizationId == tenantContext.OrganizationId.Value);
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
                u.IsActive
            })
            .ToListAsync(ct);

        var unitRoles = await identityDb.UserUnitRoles.AsNoTracking()
            .Where(ur => ur.IsActive)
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
            UnitRoles = unitRoles.Where(r => r.UserId == u.Id).Select(r => new { r.OrgUnitId, r.RoleName })
        });

        return Ok(result);
    }
}
