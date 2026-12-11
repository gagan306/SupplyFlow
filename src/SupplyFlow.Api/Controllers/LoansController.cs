using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Application.Events;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Assets.Domain;
using SupplyFlow.Modules.Assets.Infrastructure;
using SupplyFlow.Modules.Audit;
using SupplyFlow.Modules.Identity.Infrastructure;
using SupplyFlow.Modules.Loans.Domain;
using SupplyFlow.Modules.Loans.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/loans")]
[Authorize]
public sealed class LoansController(
    LoanDbContext db,
    AssetDbContext assetDb,
    IdentityDbContext identityDb,
    ITenantContext tenantContext,
    IAuditWriter auditWriter,
    IModuleEventBus eventBus) : ControllerBase
{
    public sealed record CheckoutRequest(long AssetId, long? BorrowerUserId, DateTime? DueAt, string ConditionOut, string Note);
    public sealed record ReturnRequest(string ConditionIn, string Note);
    public sealed record UpdateLoanRequest(DateTime? DueAt, string? Note);
    public sealed record ReservationRequest(long AssetId, long? UserId, DateTime FromDate, DateTime ToDate, ReservationStatus? Status);

    // ------------------------------------------------------------------
    // Loans
    // ------------------------------------------------------------------

    [HttpGet]
    [RequirePermission(PermissionNames.LoansReadSelf)]
    public async Task<IActionResult> GetLoans([FromQuery] string? status, CancellationToken ct = default)
    {
        var query = db.Loans.AsNoTracking().AsQueryable();
        if (!tenantContext.HasPermission(PermissionNames.LoansReadUnit))
        {
            if (!tenantContext.UserId.HasValue) return Forbid();
            query = query.Where(l => l.BorrowerUserId == tenantContext.UserId.Value);
        }
        if (Enum.TryParse<LoanStatus>(status, true, out var parsed))
        {
            query = query.Where(l => l.Status == parsed);
        }

        var list = await query.OrderByDescending(l => l.IssuedAt).ToListAsync(ct);
        return Ok(list);
    }

    [HttpGet("{id:long}")]
    [RequirePermission(PermissionNames.LoansReadSelf)]
    public async Task<IActionResult> GetLoan(long id, CancellationToken ct)
    {
        var loan = await db.Loans.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct);
        if (loan is null)
        {
            return NotFound(new ProblemDetails { Title = "Loan not found.", Status = 404 });
        }
        if (!tenantContext.HasPermission(PermissionNames.LoansReadUnit) && loan.BorrowerUserId != tenantContext.UserId)
        {
            return Forbid();
        }
        return Ok(loan);
    }

    [HttpPost("checkout")]
    [RequirePermission(PermissionNames.LoansReadSelf)]
    public async Task<IActionResult> Checkout([FromBody] CheckoutRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue || !tenantContext.UserId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization and user context required.", Status = 400 });
        }

        var canIssueForOthers = tenantContext.HasPermission(PermissionNames.LoansCheckout);
        var borrowerId = req.BorrowerUserId ?? tenantContext.UserId.Value;
        if (borrowerId != tenantContext.UserId.Value && !canIssueForOthers)
        {
            return Forbid();
        }

        var borrower = await identityDb.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == borrowerId, ct);
        if (borrower is null || !borrower.IsActive)
        {
            return NotFound(new ProblemDetails { Title = "Borrower not found or inactive.", Status = 404 });
        }

        var asset = await assetDb.Assets.FirstOrDefaultAsync(a => a.Id == req.AssetId, ct);
        if (asset is null)
        {
            return NotFound(new ProblemDetails { Title = "Asset not found.", Status = 404 });
        }
        if (asset.Status != AssetStatus.Available)
        {
            return Conflict(new ProblemDetails { Title = $"Asset is not available (status: {asset.Status}).", Status = 409 });
        }

        var hasOpenLoan = await db.Loans.AnyAsync(l => l.AssetId == req.AssetId && (l.Status == LoanStatus.Open || l.Status == LoanStatus.Overdue), ct);
        if (hasOpenLoan)
        {
            return Conflict(new ProblemDetails { Title = "Asset already has an open loan.", Status = 409 });
        }

        var dueAt = req.DueAt ?? DateTime.UtcNow.AddDays(7);
        if (dueAt <= DateTime.UtcNow)
        {
            return BadRequest(new ProblemDetails { Title = "Due date must be in the future.", Status = 400 });
        }

        var loan = new Loan
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            AssetId = req.AssetId,
            BorrowerUserId = borrowerId,
            IssuedBy = tenantContext.UserId.Value,
            IssuedAt = DateTime.UtcNow,
            DueAt = dueAt,
            ConditionOut = string.IsNullOrWhiteSpace(req.ConditionOut) ? "Good" : req.ConditionOut.Trim(),
            Status = LoanStatus.Open,
            Note = req.Note.Trim(),
            CreatedBy = tenantContext.UserEmail
        };
        db.Loans.Add(loan);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Conflict(new ProblemDetails { Title = "Asset already has an open loan.", Status = 409 });
        }

        assetDb.AssetStatusHistory.Add(new AssetStatusHistory
        {
            OrganizationId = asset.OrganizationId,
            AssetId = asset.Id,
            FromStatus = asset.Status,
            ToStatus = AssetStatus.CheckedOut,
            Reason = $"Checked out on loan #{loan.Id}",
            ChangedBy = tenantContext.UserId.Value,
            ChangedAt = DateTime.UtcNow,
            CreatedBy = tenantContext.UserEmail
        });
        asset.Status = AssetStatus.CheckedOut;
        await assetDb.SaveChangesAsync(ct);

        await auditWriter.WriteAsync(loan.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Loan.CheckedOut", "Loan", loan.Id.ToString(), $"Asset={asset.AssetTag},Borrower={borrower.FullName}", ct: ct);

        await eventBus.PublishAsync(new LoanCheckedOutEvent(
            loan.OrganizationId, loan.Id, asset.Id, borrowerId, asset.AssetTag, loan.DueAt, DateTime.UtcNow), ct);

        return Ok(loan);
    }

    [HttpPost("{id:long}/return")]
    [RequirePermission(PermissionNames.LoansCheckout)]
    public async Task<IActionResult> Return(long id, [FromBody] ReturnRequest req, CancellationToken ct)
    {
        var loan = await db.Loans.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (loan is null)
        {
            return NotFound(new ProblemDetails { Title = "Loan not found.", Status = 404 });
        }
        if (loan.Status is not (LoanStatus.Open or LoanStatus.Overdue))
        {
            return Conflict(new ProblemDetails { Title = "Loan is already closed.", Status = 409 });
        }

        var conditionIn = string.IsNullOrWhiteSpace(req.ConditionIn) ? "Good" : req.ConditionIn.Trim();
        loan.ReturnedAt = DateTime.UtcNow;
        loan.ReceivedBy = tenantContext.UserId;
        loan.ConditionIn = conditionIn;
        loan.Status = LoanStatus.Returned;
        if (!string.IsNullOrWhiteSpace(req.Note))
        {
            loan.Note = $"{loan.Note} | Return: {req.Note.Trim()}".Trim(' ', '|');
        }
        await db.SaveChangesAsync(ct);

        var asset = await assetDb.Assets.FirstOrDefaultAsync(a => a.Id == loan.AssetId, ct);
        if (asset is not null)
        {
            var damaged = conditionIn.Equals("Damaged", StringComparison.OrdinalIgnoreCase) ||
                          conditionIn.Equals("Poor", StringComparison.OrdinalIgnoreCase);
            var newStatus = damaged ? AssetStatus.Maintenance : AssetStatus.Available;

            assetDb.AssetStatusHistory.Add(new AssetStatusHistory
            {
                OrganizationId = asset.OrganizationId,
                AssetId = asset.Id,
                FromStatus = asset.Status,
                ToStatus = newStatus,
                Reason = $"Returned from loan #{loan.Id} ({conditionIn})",
                ChangedBy = tenantContext.UserId ?? 0,
                ChangedAt = DateTime.UtcNow,
                CreatedBy = tenantContext.UserEmail
            });
            asset.Status = newStatus;
            if (damaged)
            {
                asset.Condition = AssetCondition.Damaged;
            }
            await assetDb.SaveChangesAsync(ct);
        }

        await auditWriter.WriteAsync(loan.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Loan.Returned", "Loan", loan.Id.ToString(), $"ConditionIn={conditionIn}", ct: ct);

        await eventBus.PublishAsync(new LoanReturnedEvent(
            loan.OrganizationId, loan.Id, loan.AssetId, loan.BorrowerUserId,
            asset?.AssetTag ?? $"Asset #{loan.AssetId}", conditionIn, DateTime.UtcNow), ct);

        return Ok(loan);
    }

    [HttpPut("{id:long}")]
    [RequirePermission(PermissionNames.LoansReadSelf)]
    public async Task<IActionResult> UpdateLoan(long id, [FromBody] UpdateLoanRequest req, CancellationToken ct)
    {
        var loan = await db.Loans.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (loan is null)
        {
            return NotFound(new ProblemDetails { Title = "Loan not found.", Status = 404 });
        }
        if (!tenantContext.HasPermission(PermissionNames.LoansCheckout) && loan.BorrowerUserId != tenantContext.UserId)
        {
            return Forbid();
        }
        if (loan.Status is not (LoanStatus.Open or LoanStatus.Overdue))
        {
            return Conflict(new ProblemDetails { Title = "Closed loans cannot be edited.", Status = 409 });
        }

        if (req.DueAt.HasValue)
        {
            if (!tenantContext.HasPermission(PermissionNames.LoansCheckout))
            {
                return Forbid();
            }
            if (req.DueAt.Value <= loan.IssuedAt)
            {
                return BadRequest(new ProblemDetails { Title = "Due date must be after the issue date.", Status = 400 });
            }
            loan.DueAt = req.DueAt.Value;
        }
        if (req.Note is not null)
        {
            loan.Note = req.Note.Trim();
        }
        await db.SaveChangesAsync(ct);
        return Ok(loan);
    }

    [HttpDelete("{id:long}")]
    [RequirePermission(PermissionNames.LoansCheckout)]
    public async Task<IActionResult> CancelLoan(long id, CancellationToken ct)
    {
        var loan = await db.Loans.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (loan is null)
        {
            return NotFound(new ProblemDetails { Title = "Loan not found.", Status = 404 });
        }
        if (loan.Status is not (LoanStatus.Open or LoanStatus.Overdue))
        {
            return Conflict(new ProblemDetails { Title = "Only open loans can be cancelled.", Status = 409 });
        }

        loan.Status = LoanStatus.Returned;
        loan.IsDeleted = true;
        await db.SaveChangesAsync(ct);

        var asset = await assetDb.Assets.FirstOrDefaultAsync(a => a.Id == loan.AssetId, ct);
        if (asset is not null)
        {
            assetDb.AssetStatusHistory.Add(new AssetStatusHistory
            {
                OrganizationId = asset.OrganizationId,
                AssetId = asset.Id,
                FromStatus = asset.Status,
                ToStatus = AssetStatus.Available,
                Reason = $"Loan #{loan.Id} cancelled",
                ChangedBy = tenantContext.UserId ?? 0,
                ChangedAt = DateTime.UtcNow,
                CreatedBy = tenantContext.UserEmail
            });
            asset.Status = AssetStatus.Available;
            await assetDb.SaveChangesAsync(ct);
        }

        await auditWriter.WriteAsync(loan.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Loan.Cancelled", "Loan", loan.Id.ToString(), ct: ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Reservations
    // ------------------------------------------------------------------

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

    [HttpGet("reservations/{id:long}")]
    [RequirePermission(PermissionNames.LoansReadSelf)]
    public async Task<IActionResult> GetReservation(long id, CancellationToken ct)
    {
        var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (reservation is null)
        {
            return NotFound(new ProblemDetails { Title = "Reservation not found.", Status = 404 });
        }
        if (!tenantContext.HasPermission(PermissionNames.LoansReadUnit) && reservation.UserId != tenantContext.UserId)
        {
            return Forbid();
        }
        return Ok(reservation);
    }

    [HttpPost("reservations")]
    [RequirePermission(PermissionNames.LoansReadSelf)]
    public async Task<IActionResult> CreateReservation([FromBody] ReservationRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue || !tenantContext.UserId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization and user context required.", Status = 400 });
        }
        if (req.ToDate <= req.FromDate)
        {
            return BadRequest(new ProblemDetails { Title = "To date must be after the from date.", Status = 400 });
        }

        var userId = req.UserId ?? tenantContext.UserId.Value;
        if (userId != tenantContext.UserId.Value && !tenantContext.HasPermission(PermissionNames.LoansReadUnit))
        {
            return Forbid();
        }
        if (!await assetDb.Assets.AnyAsync(a => a.Id == req.AssetId, ct))
        {
            return NotFound(new ProblemDetails { Title = "Asset not found.", Status = 404 });
        }

        var reservation = new Reservation
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            AssetId = req.AssetId,
            UserId = userId,
            FromDate = req.FromDate,
            ToDate = req.ToDate,
            Status = req.Status ?? ReservationStatus.Pending,
            CreatedBy = tenantContext.UserEmail
        };
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync(ct);
        return Ok(reservation);
    }

    [HttpPut("reservations/{id:long}")]
    [RequirePermission(PermissionNames.LoansReadSelf)]
    public async Task<IActionResult> UpdateReservation(long id, [FromBody] ReservationRequest req, CancellationToken ct)
    {
        var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (reservation is null)
        {
            return NotFound(new ProblemDetails { Title = "Reservation not found.", Status = 404 });
        }
        if (!tenantContext.HasPermission(PermissionNames.LoansReadUnit) && reservation.UserId != tenantContext.UserId)
        {
            return Forbid();
        }
        if (req.ToDate <= req.FromDate)
        {
            return BadRequest(new ProblemDetails { Title = "To date must be after the from date.", Status = 400 });
        }

        reservation.AssetId = req.AssetId;
        reservation.FromDate = req.FromDate;
        reservation.ToDate = req.ToDate;
        if (req.Status.HasValue)
        {
            reservation.Status = req.Status.Value;
        }
        await db.SaveChangesAsync(ct);
        return Ok(reservation);
    }

    [HttpDelete("reservations/{id:long}")]
    [RequirePermission(PermissionNames.LoansReadSelf)]
    public async Task<IActionResult> DeleteReservation(long id, CancellationToken ct)
    {
        var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (reservation is null)
        {
            return NotFound(new ProblemDetails { Title = "Reservation not found.", Status = 404 });
        }
        if (!tenantContext.HasPermission(PermissionNames.LoansReadUnit) && reservation.UserId != tenantContext.UserId)
        {
            return Forbid();
        }

        reservation.IsDeleted = true;
        reservation.Status = ReservationStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
