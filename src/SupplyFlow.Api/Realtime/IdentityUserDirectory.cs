using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Identity;
using SupplyFlow.Modules.Identity.Infrastructure;

namespace SupplyFlow.Api.Realtime;

// The API host is the composition root: it is the only place allowed to see both the
// directory contract and the Identity schema.
public sealed class IdentityUserDirectory(IdentityDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyList<long>> GetActiveUserIdsInUnitAsync(
        long organizationId,
        long orgUnitId,
        CancellationToken ct = default)
    {
        var homeUnitUsers = await db.Users.AsNoTracking()
            .Where(u => u.IsActive && u.OrganizationId == organizationId && u.OrgUnitId == orgUnitId)
            .Select(u => u.Id)
            .ToListAsync(ct);

        var roleHolders = await db.UserUnitRoles.AsNoTracking()
            .Where(r => r.IsActive && r.OrganizationId == organizationId && r.OrgUnitId == orgUnitId)
            .Select(r => r.UserId)
            .ToListAsync(ct);

        return homeUnitUsers.Concat(roleHolders).Distinct().ToList();
    }
}
