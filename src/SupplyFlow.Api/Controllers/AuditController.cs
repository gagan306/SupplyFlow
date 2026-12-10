using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Audit.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/audit")]
[Authorize]
public sealed class AuditController(AuditDbContext db, ITenantContext tenantContext) : ControllerBase
{
    [HttpGet("logs")]
    [RequirePermission(PermissionNames.AuditRead)]
    public async Task<IActionResult> GetLogs([FromQuery] int limit = 50, CancellationToken ct = default)
    {
        var query = db.AuditLogs.AsNoTracking().AsQueryable();
        if (!tenantContext.IsPlatformAdmin && tenantContext.OrganizationId.HasValue)
        {
            query = query.Where(a => a.OrganizationId == tenantContext.OrganizationId.Value);
        }

        var list = await query
            .OrderByDescending(a => a.CreatedAt)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(ct);

        return Ok(list);
    }

    [HttpGet("outbox")]
    [RequirePermission(PermissionNames.AuditRead)]
    public async Task<IActionResult> GetOutbox(CancellationToken ct)
    {
        var query = db.OutboxMessages.AsNoTracking().AsQueryable();
        if (!tenantContext.IsPlatformAdmin && tenantContext.OrganizationId.HasValue)
        {
            query = query.Where(o => o.OrganizationId == tenantContext.OrganizationId.Value);
        }

        return Ok(await query.OrderByDescending(o => o.CreatedAt).Take(50).ToListAsync(ct));
    }
}
