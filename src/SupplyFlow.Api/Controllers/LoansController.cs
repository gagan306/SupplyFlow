using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Loans.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/loans")]
[Authorize]
public sealed class LoansController(LoanDbContext db, ITenantContext tenantContext) : ControllerBase
{
    [HttpGet]
    [RequirePermission(PermissionNames.LoansReadSelf)]
    public async Task<IActionResult> GetLoans(CancellationToken ct)
    {
        var query = db.Loans.AsNoTracking().AsQueryable();
        if (!tenantContext.HasPermission(PermissionNames.LoansReadUnit))
        {
            if (!tenantContext.UserId.HasValue) return Forbid();
            query = query.Where(l => l.BorrowerUserId == tenantContext.UserId.Value);
        }

        var list = await query.OrderByDescending(l => l.IssuedAt).ToListAsync(ct);
        return Ok(list);
    }

    [HttpGet("reservations")]
    [RequirePermission(PermissionNames.LoansReadSelf)]
    public async Task<IActionResult> GetReservations(CancellationToken ct)
    {
        var query = db.Reservations.AsNoTracking().AsQueryable();
        if (!tenantContext.HasPermission(PermissionNames.LoansReadUnit) && tenantContext.UserId.HasValue)
        {
            query = query.Where(r => r.UserId == tenantContext.UserId.Value);
        }

        return Ok(await query.OrderBy(r => r.FromDate).ToListAsync(ct));
    }
}
