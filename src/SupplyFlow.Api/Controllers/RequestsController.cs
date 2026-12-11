using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Application.Events;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Audit;
using SupplyFlow.Modules.Organization.Infrastructure;
using SupplyFlow.Modules.Requests.Domain;
using SupplyFlow.Modules.Requests.Infrastructure;
using SupplyFlow.Modules.Stock.Domain;
using SupplyFlow.Modules.Stock.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/requests")]
[Authorize]
public sealed class RequestsController(
    RequestDbContext db,
    OrganizationDbContext orgDb,
    StockDbContext stockDb,
    ITenantContext tenantContext,
    IAuditWriter auditWriter,
    IModuleEventBus eventBus) : ControllerBase
{
    public sealed record CreateSupplyRequestLineDto(long ItemId, decimal RequestedQty, string Note);
    public sealed record CreateSupplyRequestDto(RequestPriority Priority, string Reason, IReadOnlyList<CreateSupplyRequestLineDto> Lines);
    public sealed record UpdateSupplyRequestDto(RequestPriority Priority, string Reason, IReadOnlyList<CreateSupplyRequestLineDto> Lines);
    public sealed record DecisionLineDto(long LineId, decimal ApprovedQty);
    public sealed record DecisionDto(ApprovalDecision Decision, string Comment, IReadOnlyList<DecisionLineDto>? Lines);
    public sealed record DispatchRequestDto(long FromLocationId, long ToLocationId, string Note);
    public sealed record ReceiveRequestDto(long ShipmentId);

    // ------------------------------------------------------------------
    // Reads
    // ------------------------------------------------------------------

    [HttpGet]
    [RequirePermission(PermissionNames.RequestsRead)]
    public async Task<IActionResult> GetRequests([FromQuery] string? status, CancellationToken ct = default)
    {
        var query = db.SupplyRequests.AsNoTracking().AsQueryable();
        if (tenantContext.ScopedUnitIds.Count > 0)
        {
            query = query.Where(r =>
                tenantContext.ScopedUnitIds.Contains(r.RequestingUnitId) ||
                tenantContext.ScopedUnitIds.Contains(r.SupplyingUnitId));
        }
        if (Enum.TryParse<SupplyRequestStatus>(status, true, out var parsed))
        {
            query = query.Where(r => r.Status == parsed);
        }

        var list = await query.OrderByDescending(r => r.CreatedAt).ToListAsync(ct);
        return Ok(list);
    }

    [HttpGet("{id:long}")]
    [RequirePermission(PermissionNames.RequestsRead)]
    public async Task<IActionResult> GetRequest(long id, CancellationToken ct)
    {
        var req = await db.SupplyRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (req is null)
        {
            return NotFound(new ProblemDetails { Title = "Supply request not found.", Status = 404 });
        }
        if (tenantContext.ScopedUnitIds.Count > 0 &&
            !tenantContext.ScopedUnitIds.Contains(req.RequestingUnitId) &&
            !tenantContext.ScopedUnitIds.Contains(req.SupplyingUnitId))
        {
            return Forbid();
        }

        var lines = await db.SupplyRequestLines.AsNoTracking().Where(l => l.RequestId == id).OrderBy(l => l.Id).ToListAsync(ct);
        var approvals = await db.RequestApprovals.AsNoTracking().Where(a => a.RequestId == id).OrderBy(a => a.DecidedAt).ToListAsync(ct);
        var shipments = await db.Shipments.AsNoTracking().Where(s => s.RequestId == id).OrderByDescending(s => s.CreatedAt).ToListAsync(ct);
        var shipmentIds = shipments.Select(s => s.Id).ToList();
        var shipmentLines = await db.ShipmentLines.AsNoTracking().Where(l => shipmentIds.Contains(l.ShipmentId)).ToListAsync(ct);

        return Ok(new
        {
            Request = req,
            Lines = lines,
            Approvals = approvals,
            Shipments = shipments.Select(s => new
            {
                Shipment = s,
                Lines = shipmentLines.Where(l => l.ShipmentId == s.Id)
            })
        });
    }

    // ------------------------------------------------------------------
    // Create / update / cancel / delete
    // ------------------------------------------------------------------

    [HttpPost]
    [RequirePermission(PermissionNames.RequestsCreate)]
    public async Task<IActionResult> CreateRequest([FromBody] CreateSupplyRequestDto dto, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue || !tenantContext.ActiveOrgUnitId.HasValue || !tenantContext.UserId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Active organization and unit context required.", Status = 400 });
        }
        if (dto.Lines.Count == 0)
        {
            return BadRequest(new ProblemDetails { Title = "At least one request line is required.", Status = 400 });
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

        await eventBus.PublishAsync(new SupplyRequestSubmittedEvent(
            req.OrganizationId, req.Id, req.RequestNumber, req.RequestedBy,
            req.RequestingUnitId, req.SupplyingUnitId, dto.Lines.Count, DateTime.UtcNow), ct);

        return CreatedAtAction(nameof(GetRequest), new { id = req.Id }, req);
    }

    [HttpPut("{id:long}")]
    [RequirePermission(PermissionNames.RequestsCreate)]
    public async Task<IActionResult> UpdateRequest(long id, [FromBody] UpdateSupplyRequestDto dto, CancellationToken ct)
    {
        var req = await db.SupplyRequests.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (req is null)
        {
            return NotFound(new ProblemDetails { Title = "Supply request not found.", Status = 404 });
        }
        if (req.RequestedBy != tenantContext.UserId)
        {
            return Forbid();
        }
        if (req.Status is not (SupplyRequestStatus.Draft or SupplyRequestStatus.Submitted))
        {
            return Conflict(new ProblemDetails { Title = "Only draft or submitted requests can be edited.", Status = 409 });
        }
        if (dto.Lines.Count == 0)
        {
            return BadRequest(new ProblemDetails { Title = "At least one request line is required.", Status = 400 });
        }

        req.Priority = dto.Priority;
        req.Reason = dto.Reason.Trim();

        var existing = await db.SupplyRequestLines.Where(l => l.RequestId == id).ToListAsync(ct);
        db.SupplyRequestLines.RemoveRange(existing);
        foreach (var line in dto.Lines)
        {
            db.SupplyRequestLines.Add(new SupplyRequestLine
            {
                OrganizationId = req.OrganizationId,
                RequestId = req.Id,
                ItemId = line.ItemId,
                RequestedQty = line.RequestedQty,
                Note = line.Note.Trim(),
                CreatedBy = tenantContext.UserEmail
            });
        }
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(req.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "SupplyRequest.Updated", "SupplyRequest", req.Id.ToString(), $"Priority={req.Priority},Lines={dto.Lines.Count}", ct: ct);
        return Ok(req);
    }

    [HttpPost("{id:long}/cancel")]
    [RequirePermission(PermissionNames.RequestsCreate)]
    public async Task<IActionResult> Cancel(long id, CancellationToken ct)
    {
        var req = await db.SupplyRequests.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (req is null)
        {
            return NotFound(new ProblemDetails { Title = "Supply request not found.", Status = 404 });
        }
        if (req.RequestedBy != tenantContext.UserId)
        {
            return Forbid();
        }
        if (req.Status is not (SupplyRequestStatus.Draft or SupplyRequestStatus.Submitted))
        {
            return Conflict(new ProblemDetails { Title = "Only draft or submitted requests can be cancelled.", Status = 409 });
        }

        req.Status = SupplyRequestStatus.Cancelled;
        req.ClosedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(req.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "SupplyRequest.Cancelled", "SupplyRequest", req.Id.ToString(), ct: ct);
        return Ok(req);
    }

    [HttpDelete("{id:long}")]
    [RequirePermission(PermissionNames.RequestsCreate)]
    public async Task<IActionResult> DeleteRequest(long id, CancellationToken ct)
    {
        var req = await db.SupplyRequests.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (req is null)
        {
            return NotFound(new ProblemDetails { Title = "Supply request not found.", Status = 404 });
        }
        if (req.RequestedBy != tenantContext.UserId &&
            !tenantContext.HasPermission(PermissionNames.RequestsApprove))
        {
            return Forbid();
        }
        if (req.Status is not (SupplyRequestStatus.Draft or SupplyRequestStatus.Cancelled or SupplyRequestStatus.Rejected))
        {
            return Conflict(new ProblemDetails { Title = "Only draft, cancelled or rejected requests can be deleted.", Status = 409 });
        }

        req.IsDeleted = true;
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(req.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "SupplyRequest.Deleted", "SupplyRequest", req.Id.ToString(), $"Number={req.RequestNumber}", ct: ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Approval
    // ------------------------------------------------------------------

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

        if (req.Status is not (SupplyRequestStatus.Submitted or SupplyRequestStatus.Escalated))
        {
            return Conflict(new ProblemDetails { Title = "This request is not waiting for a decision.", Status = 409 });
        }

        req.Status = dto.Decision switch
        {
            ApprovalDecision.Approved => SupplyRequestStatus.Approved,
            ApprovalDecision.Partial => SupplyRequestStatus.PartiallyApproved,
            ApprovalDecision.Rejected => SupplyRequestStatus.Rejected,
            ApprovalDecision.Escalated => SupplyRequestStatus.Escalated,
            _ => req.Status
        };

        var lines = await db.SupplyRequestLines.Where(l => l.RequestId == id).ToListAsync(ct);
        if (dto.Decision is ApprovalDecision.Approved or ApprovalDecision.Partial)
        {
            foreach (var line in lines)
            {
                var requested = dto.Lines?.FirstOrDefault(l => l.LineId == line.Id);
                line.ApprovedQty = requested?.ApprovedQty
                    ?? (dto.Decision == ApprovalDecision.Approved ? line.RequestedQty : line.ApprovedQty);
            }
        }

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

        if (dto.Decision == ApprovalDecision.Escalated)
        {
            await CreateEscalatedRequestAsync(req, lines, ct);
        }

        await auditWriter.WriteAsync(req.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, $"SupplyRequest.{dto.Decision}", "SupplyRequest", req.Id.ToString(), $"Comment={dto.Comment}", ct: ct);

        await eventBus.PublishAsync(new SupplyRequestDecidedEvent(
            req.OrganizationId, req.Id, req.RequestNumber, req.RequestedBy,
            tenantContext.UserId ?? 0, dto.Decision.ToString(), dto.Comment.Trim(), DateTime.UtcNow), ct);

        return Ok(req);
    }

    // ------------------------------------------------------------------
    // Dispatch / receive
    // ------------------------------------------------------------------

    [HttpPost("{id:long}/dispatch")]
    [RequirePermission(PermissionNames.RequestsDispatch)]
    public async Task<IActionResult> Dispatch(long id, [FromBody] DispatchRequestDto dto, CancellationToken ct)
    {
        var req = await db.SupplyRequests.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (req is null)
        {
            return NotFound(new ProblemDetails { Title = "Supply request not found.", Status = 404 });
        }
        if (req.Status is not (SupplyRequestStatus.Approved or SupplyRequestStatus.PartiallyApproved))
        {
            return Conflict(new ProblemDetails { Title = "Only approved requests can be dispatched.", Status = 409 });
        }
        if (tenantContext.ScopedUnitIds.Count > 0 &&
            !tenantContext.ScopedUnitIds.Contains(req.SupplyingUnitId) &&
            !tenantContext.ScopedUnitIds.Contains(req.RequestingUnitId))
        {
            return Forbid();
        }

        var fromLocation = await orgDb.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == dto.FromLocationId, ct);
        if (fromLocation is null)
        {
            return NotFound(new ProblemDetails { Title = "Source location not found.", Status = 404 });
        }
        if (tenantContext.ScopedUnitIds.Count > 0 && !tenantContext.ScopedUnitIds.Contains(fromLocation.OrgUnitId))
        {
            return Forbid();
        }
        if (!await orgDb.Locations.AnyAsync(l => l.Id == dto.ToLocationId, ct))
        {
            return NotFound(new ProblemDetails { Title = "Destination location not found.", Status = 404 });
        }

        var lines = await db.SupplyRequestLines.Where(l => l.RequestId == id).ToListAsync(ct);
        var dispatchable = lines
            .Select(l => new
            {
                Line = l,
                Qty = l.ApprovedQty > 0 ? l.ApprovedQty - l.DispatchedQty : l.RequestedQty - l.DispatchedQty
            })
            .Where(x => x.Qty > 0)
            .ToList();

        if (dispatchable.Count == 0)
        {
            return Conflict(new ProblemDetails { Title = "There is nothing left to dispatch.", Status = 409 });
        }

        // Verify source stock first so a failed check changes nothing.
        foreach (var entry in dispatchable)
        {
            var balance = await stockDb.StockBalances.AsNoTracking()
                .FirstOrDefaultAsync(b => b.ItemId == entry.Line.ItemId && b.LocationId == dto.FromLocationId, ct);
            var available = balance is null ? 0 : balance.Quantity - balance.ReservedQty;
            if (available < entry.Qty)
            {
                return Conflict(new ProblemDetails
                {
                    Title = $"Not enough stock for item #{entry.Line.ItemId}: available {available}, needed {entry.Qty}.",
                    Status = 409
                });
            }
        }

        var shipment = new Shipment
        {
            OrganizationId = req.OrganizationId,
            RequestId = req.Id,
            FromLocationId = dto.FromLocationId,
            ToLocationId = dto.ToLocationId,
            Status = ShipmentStatus.Dispatched,
            DispatchedBy = tenantContext.UserId,
            DispatchedAt = DateTime.UtcNow,
            CreatedBy = tenantContext.UserEmail
        };
        db.Shipments.Add(shipment);
        await db.SaveChangesAsync(ct);

        foreach (var entry in dispatchable)
        {
            db.ShipmentLines.Add(new ShipmentLine
            {
                OrganizationId = req.OrganizationId,
                ShipmentId = shipment.Id,
                ItemId = entry.Line.ItemId,
                Quantity = entry.Qty,
                CreatedBy = tenantContext.UserEmail
            });
            entry.Line.DispatchedQty += entry.Qty;

            var balance = await stockDb.StockBalances
                .FirstOrDefaultAsync(b => b.ItemId == entry.Line.ItemId && b.LocationId == dto.FromLocationId, ct);
            if (balance is null) continue;
            balance.Quantity -= entry.Qty;
            stockDb.StockMovements.Add(new StockMovement
            {
                OrganizationId = req.OrganizationId,
                ItemId = entry.Line.ItemId,
                LocationId = dto.FromLocationId,
                MovementType = StockMovementType.TransferOut,
                Quantity = -entry.Qty,
                ReferenceType = "Shipment",
                ReferenceId = shipment.Id,
                Note = string.IsNullOrWhiteSpace(dto.Note) ? $"Dispatched for {req.RequestNumber}" : dto.Note.Trim(),
                CreatedBy = tenantContext.UserEmail
            });
        }

        try
        {
            await stockDb.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails { Title = "Stock changed while dispatching. Verify balances and try again.", Status = 409 });
        }

        req.Status = SupplyRequestStatus.Dispatched;
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(req.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "SupplyRequest.Dispatched", "SupplyRequest", req.Id.ToString(), $"Shipment={shipment.Id},Lines={dispatchable.Count}", ct: ct);

        await eventBus.PublishAsync(new SupplyRequestDispatchedEvent(
            req.OrganizationId, req.Id, req.RequestNumber, req.RequestedBy,
            shipment.Id, dispatchable.Count, DateTime.UtcNow), ct);

        return Ok(new { Request = req, Shipment = shipment });
    }

    [HttpPost("{id:long}/receive")]
    [RequirePermission(PermissionNames.RequestsDispatch)]
    public async Task<IActionResult> Receive(long id, [FromBody] ReceiveRequestDto dto, CancellationToken ct)
    {
        var req = await db.SupplyRequests.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (req is null)
        {
            return NotFound(new ProblemDetails { Title = "Supply request not found.", Status = 404 });
        }

        var shipment = await db.Shipments.FirstOrDefaultAsync(s => s.Id == dto.ShipmentId && s.RequestId == id, ct);
        if (shipment is null)
        {
            return NotFound(new ProblemDetails { Title = "Shipment not found for this request.", Status = 404 });
        }
        if (shipment.Status == ShipmentStatus.Received)
        {
            return Conflict(new ProblemDetails { Title = "Shipment already received.", Status = 409 });
        }

        var toLocation = await orgDb.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == shipment.ToLocationId, ct);
        if (toLocation is null)
        {
            return NotFound(new ProblemDetails { Title = "Destination location not found.", Status = 404 });
        }
        if (tenantContext.ScopedUnitIds.Count > 0 && !tenantContext.ScopedUnitIds.Contains(toLocation.OrgUnitId))
        {
            return Forbid();
        }

        var shipmentLines = await db.ShipmentLines.Where(l => l.ShipmentId == shipment.Id).ToListAsync(ct);
        var requestLines = await db.SupplyRequestLines.Where(l => l.RequestId == id).ToListAsync(ct);

        foreach (var line in shipmentLines)
        {
            var balance = await stockDb.StockBalances
                .FirstOrDefaultAsync(b => b.ItemId == line.ItemId && b.LocationId == shipment.ToLocationId, ct);
            if (balance is null)
            {
                balance = new StockBalance
                {
                    OrganizationId = req.OrganizationId,
                    ItemId = line.ItemId,
                    LocationId = shipment.ToLocationId,
                    Quantity = 0,
                    ReservedQty = 0,
                    CreatedBy = tenantContext.UserEmail
                };
                stockDb.StockBalances.Add(balance);
            }
            balance.Quantity += line.Quantity;
            stockDb.StockMovements.Add(new StockMovement
            {
                OrganizationId = req.OrganizationId,
                ItemId = line.ItemId,
                LocationId = shipment.ToLocationId,
                MovementType = StockMovementType.TransferIn,
                Quantity = line.Quantity,
                ReferenceType = "Shipment",
                ReferenceId = shipment.Id,
                Note = $"Received for {req.RequestNumber}",
                CreatedBy = tenantContext.UserEmail
            });

            var requestLine = requestLines.FirstOrDefault(l => l.ItemId == line.ItemId);
            if (requestLine is not null)
            {
                requestLine.ReceivedQty += line.Quantity;
            }
        }

        shipment.Status = ShipmentStatus.Received;
        shipment.ReceivedBy = tenantContext.UserId;
        shipment.ReceivedAt = DateTime.UtcNow;

        var stillOutstanding = await db.Shipments
            .AnyAsync(s => s.RequestId == id && s.Id != shipment.Id && s.Status == ShipmentStatus.Dispatched, ct);

        if (stillOutstanding)
        {
            req.Status = SupplyRequestStatus.Dispatched;
        }
        else
        {
            req.Status = SupplyRequestStatus.Received;
            req.ClosedAt = DateTime.UtcNow;
        }

        await stockDb.SaveChangesAsync(ct);
        await db.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(req.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "SupplyRequest.Received", "SupplyRequest", req.Id.ToString(), $"Shipment={shipment.Id}", ct: ct);

        await eventBus.PublishAsync(new SupplyRequestReceivedEvent(
            req.OrganizationId, req.Id, req.RequestNumber, req.RequestedBy,
            shipment.Id, DateTime.UtcNow), ct);

        return Ok(new { Request = req, Shipment = shipment });
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private async Task CreateEscalatedRequestAsync(SupplyRequest source, IReadOnlyList<SupplyRequestLine> lines, CancellationToken ct)
    {
        var supplyingUnit = await orgDb.OrgUnits.AsNoTracking().FirstOrDefaultAsync(u => u.Id == source.SupplyingUnitId, ct);
        var parentUnitId = supplyingUnit?.ParentId ?? source.SupplyingUnitId;

        var number = $"SR-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
        var escalated = new SupplyRequest
        {
            OrganizationId = source.OrganizationId,
            RequestNumber = number,
            RequestingUnitId = source.SupplyingUnitId,
            SupplyingUnitId = parentUnitId,
            ParentRequestId = source.Id,
            RequestedBy = tenantContext.UserId ?? source.RequestedBy,
            Priority = source.Priority,
            Status = SupplyRequestStatus.Submitted,
            Reason = $"Escalated from {source.RequestNumber}: {source.Reason}",
            SubmittedAt = DateTime.UtcNow,
            CreatedBy = tenantContext.UserEmail
        };
        db.SupplyRequests.Add(escalated);
        await db.SaveChangesAsync(ct);

        foreach (var line in lines)
        {
            db.SupplyRequestLines.Add(new SupplyRequestLine
            {
                OrganizationId = source.OrganizationId,
                RequestId = escalated.Id,
                ItemId = line.ItemId,
                RequestedQty = line.RequestedQty,
                Note = line.Note,
                CreatedBy = tenantContext.UserEmail
            });
        }
        await db.SaveChangesAsync(ct);
    }
}
