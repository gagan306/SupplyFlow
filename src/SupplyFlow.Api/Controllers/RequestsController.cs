using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Audit;
using SupplyFlow.Modules.Organization.Infrastructure;
using SupplyFlow.Modules.Requests.Domain;
using SupplyFlow.Modules.Requests.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/requests")]
[Authorize]
public sealed class RequestsController(
    RequestDbContext db,
    OrganizationDbContext orgDb,
    ITenantContext tenantContext,
    IAuditWriter auditWriter) : ControllerBase
{
    public sealed record CreateSupplyRequestLineDto(long ItemId, decimal RequestedQty, string Note);
    public sealed record CreateSupplyRequestDto(RequestPriority Priority, string Reason, IReadOnlyList<CreateSupplyRequestLineDto> Lines);
    public sealed record DecisionDto(ApprovalDecision Decision, string Comment);

    [HttpGet]
    [RequirePermission(PermissionNames.RequestsRead)]
    public async Task<IActionResult> GetRequests(CancellationToken ct)
    {
        var query = db.SupplyRequests.AsNoTracking().AsQueryable();
        if (tenantContext.ScopedUnitIds.Count > 0)
        {
            query = query.Where(r =>
                tenantContext.ScopedUnitIds.Contains(r.RequestingUnitId) ||
                tenantContext.ScopedUnitIds.Contains(r.SupplyingUnitId));
        }

        var list = await query.OrderByDescending(r => r.CreatedAt).ToListAsync(ct);
        return Ok(list);
    }

    [HttpPost]
    [RequirePermission(PermissionNames.RequestsCreate)]
    public async Task<IActionResult> CreateRequest([FromBody] CreateSupplyRequestDto dto, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue || !tenantContext.ActiveOrgUnitId.HasValue || !tenantContext.UserId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Active organization and unit context required.", Status = 400 });
        }

        var currentUnit = await orgDb.OrgUnits.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == tenantContext.ActiveOrgUnitId.Value, ct);
        if (currentUnit is null)
        {
            return NotFound(new ProblemDetails { Title = "Active unit not found.", Status = 404 });
        }

        var supplyingUnitId = currentUnit.ParentId ?? currentUnit.Id;
        var number = $"SR-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";

        var req = new SupplyRequest
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            RequestNumber = number,
            RequestingUnitId = currentUnit.Id,
            SupplyingUnitId = supplyingUnitId,
            RequestedBy = tenantContext.UserId.Value,
            Priority = dto.Priority,
            Status = SupplyRequestStatus.Submitted,
            Reason = dto.Reason.Trim(),
            SubmittedAt = DateTime.UtcNow,
            CreatedBy = tenantContext.UserEmail
        };

        db.SupplyRequests.Add(req);
        await db.SaveChangesAsync(ct);

        foreach (var line in dto.Lines)
        {
            db.SupplyRequestLines.Add(new SupplyRequestLine
            {
                OrganizationId = tenantContext.OrganizationId.Value,
                RequestId = req.Id,
                ItemId = line.ItemId,
                RequestedQty = line.RequestedQty,
                Note = line.Note.Trim(),
                CreatedBy = tenantContext.UserEmail
            });
        }
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(req.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "SupplyRequest.Submitted", "SupplyRequest", req.Id.ToString(), $"Number={req.RequestNumber}", ct: ct);
        return Ok(req);
    }

    [HttpPost("{id:long}/decision")]
    [RequirePermission(PermissionNames.RequestsApprove)]
    public async Task<IActionResult> Decide(long id, [FromBody] DecisionDto dto, CancellationToken ct)
    {
        var req = await db.SupplyRequests.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (req is null)
        {
            return NotFound();
        }

        if (tenantContext.ScopedUnitIds.Count > 0 && !tenantContext.ScopedUnitIds.Contains(req.SupplyingUnitId))
        {
            return Forbid();
        }

        if (req.RequestedBy == tenantContext.UserId)
        {
            return BadRequest(new ProblemDetails { Title = "You cannot approve your own supply request.", Status = 400 });
        }

        req.Status = dto.Decision switch
        {
            ApprovalDecision.Approved => SupplyRequestStatus.Approved,
            ApprovalDecision.Partial => SupplyRequestStatus.PartiallyApproved,
            ApprovalDecision.Rejected => SupplyRequestStatus.Rejected,
            ApprovalDecision.Escalated => SupplyRequestStatus.Escalated,
            _ => req.Status
        };

        db.RequestApprovals.Add(new RequestApproval
        {
            OrganizationId = req.OrganizationId,
            RequestId = req.Id,
            ApproverId = tenantContext.UserId ?? 0,
            Decision = dto.Decision,
            Comment = dto.Comment.Trim(),
            DecidedAt = DateTime.UtcNow,
            CreatedBy = tenantContext.UserEmail
        });
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(req.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, $"SupplyRequest.{dto.Decision}", "SupplyRequest", req.Id.ToString(), $"Comment={dto.Comment}", ct: ct);
        return Ok(req);
    }
}
