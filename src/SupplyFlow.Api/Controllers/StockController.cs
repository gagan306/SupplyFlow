using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Audit;
using SupplyFlow.Modules.Organization.Infrastructure;
using SupplyFlow.Modules.Stock.Domain;
using SupplyFlow.Modules.Stock.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/stock")]
[Authorize]
public sealed class StockController(
    StockDbContext stockDb,
    OrganizationDbContext orgDb,
    ITenantContext tenantContext,
    IAuditWriter auditWriter) : ControllerBase
{
    public sealed record ReceiptLineDto(long ItemId, decimal Quantity, decimal UnitCost);
    public sealed record ReceiveStockRequest(long LocationId, long SupplierId, string? ReceiptNumber, IReadOnlyList<ReceiptLineDto> Lines);
    public sealed record IssueStockRequest(long ItemId, long LocationId, decimal Quantity, string Note);
    public sealed record AdjustStockRequest(long ItemId, long LocationId, decimal QuantityDelta, string Note);
    public sealed record TransferStockRequest(long ItemId, long FromLocationId, long ToLocationId, decimal Quantity, string Note);

    // ------------------------------------------------------------------
    // Reads
    // ------------------------------------------------------------------

    [HttpGet("balances")]
    [RequirePermission(PermissionNames.StockRead)]
    public async Task<IActionResult> GetBalances(CancellationToken ct)
    {
        var allowedLocIds = await GetScopedLocationIdsAsync(ct);
        var query = stockDb.StockBalances.AsNoTracking().AsQueryable();
        if (allowedLocIds.Count > 0)
        {
            query = query.Where(b => allowedLocIds.Contains(b.LocationId));
        }

        var balances = await query
            .OrderBy(b => b.ItemId)
            .ThenBy(b => b.LocationId)
            .Select(b => new
            {
                b.Id,
                b.ItemId,
                b.LocationId,
                OnHandQty = b.Quantity,
                b.ReservedQty,
                AvailableQty = b.Quantity - b.ReservedQty,
                b.UpdatedAt
            })
            .ToListAsync(ct);

        return Ok(balances);
    }

    [HttpGet("balances/{id:long}")]
    [RequirePermission(PermissionNames.StockRead)]
    public async Task<IActionResult> GetBalance(long id, CancellationToken ct)
    {
        var balance = await stockDb.StockBalances.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (balance is null)
        {
            return NotFound(new ProblemDetails { Title = "Stock balance not found.", Status = 404 });
        }
        if (!await IsLocationAllowedAsync(balance.LocationId, ct))
        {
            return Forbid();
        }
        return Ok(new
        {
            balance.Id,
            balance.ItemId,
            balance.LocationId,
            OnHandQty = balance.Quantity,
            balance.ReservedQty,
            AvailableQty = balance.Quantity - balance.ReservedQty,
            balance.UpdatedAt
        });
    }

    [HttpGet("movements")]
    [RequirePermission(PermissionNames.StockRead)]
    public async Task<IActionResult> GetMovements([FromQuery] int limit = 50, [FromQuery] long? itemId = null, [FromQuery] long? locationId = null, CancellationToken ct = default)
    {
        var allowedLocIds = await GetScopedLocationIdsAsync(ct);
        var query = stockDb.StockMovements.AsNoTracking().AsQueryable();
        if (allowedLocIds.Count > 0)
        {
            query = query.Where(m => allowedLocIds.Contains(m.LocationId));
        }
        if (itemId.HasValue)
        {
            query = query.Where(m => m.ItemId == itemId.Value);
        }
        if (locationId.HasValue)
        {
            query = query.Where(m => m.LocationId == locationId.Value);
        }

        var list = await query
            .OrderByDescending(m => m.CreatedAt)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(ct);

        return Ok(list);
    }

    [HttpGet("receipts")]
    [RequirePermission(PermissionNames.StockRead)]
    public async Task<IActionResult> GetReceipts(CancellationToken ct)
    {
        var allowedLocIds = await GetScopedLocationIdsAsync(ct);
        var query = stockDb.GoodsReceipts.AsNoTracking().AsQueryable();
        if (allowedLocIds.Count > 0)
        {
            query = query.Where(r => allowedLocIds.Contains(r.LocationId));
        }

        return Ok(await query.OrderByDescending(r => r.ReceivedAt).ToListAsync(ct));
    }

    [HttpGet("receipts/{id:long}")]
    [RequirePermission(PermissionNames.StockRead)]
    public async Task<IActionResult> GetReceipt(long id, CancellationToken ct)
    {
        var receipt = await stockDb.GoodsReceipts.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (receipt is null)
        {
            return NotFound(new ProblemDetails { Title = "Goods receipt not found.", Status = 404 });
        }
        if (!await IsLocationAllowedAsync(receipt.LocationId, ct))
        {
            return Forbid();
        }

        var lines = await stockDb.GoodsReceiptLines.AsNoTracking()
            .Where(l => l.ReceiptId == id)
            .OrderBy(l => l.ItemId)
            .ToListAsync(ct);

        return Ok(new { Receipt = receipt, Lines = lines });
    }

    [HttpGet("low-stock")]
    [RequirePermission(PermissionNames.StockRead)]
    public async Task<IActionResult> GetLowStock([FromQuery] decimal threshold = 20, CancellationToken ct = default)
    {
        var allowedLocIds = await GetScopedLocationIdsAsync(ct);
        var query = stockDb.StockBalances.AsNoTracking().AsQueryable();
        if (allowedLocIds.Count > 0)
        {
            query = query.Where(b => allowedLocIds.Contains(b.LocationId));
        }

        var list = await query
            .Where(b => b.Quantity - b.ReservedQty <= threshold)
            .OrderBy(b => b.Quantity - b.ReservedQty)
            .Select(b => new { b.Id, b.ItemId, b.LocationId, AvailableQty = b.Quantity - b.ReservedQty })
            .ToListAsync(ct);

        return Ok(list);
    }

    // ------------------------------------------------------------------
    // Writes (append-only ledger: create movements, never edit them)
    // ------------------------------------------------------------------

    [HttpPost("receipts")]
    [RequirePermission(PermissionNames.StockWrite)]
    public async Task<IActionResult> Receive([FromBody] ReceiveStockRequest req, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue)
        {
            return BadRequest(new ProblemDetails { Title = "Organization context required.", Status = 400 });
        }
        if (req.Lines.Count == 0)
        {
            return BadRequest(new ProblemDetails { Title = "At least one receipt line is required.", Status = 400 });
        }
        if (!await orgDb.Locations.AnyAsync(l => l.Id == req.LocationId, ct))
        {
            return NotFound(new ProblemDetails { Title = "Location not found.", Status = 404 });
        }

        var receiptNumber = string.IsNullOrWhiteSpace(req.ReceiptNumber)
            ? $"GRN-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}"
            : req.ReceiptNumber.Trim().ToUpperInvariant();
        if (await stockDb.GoodsReceipts.AnyAsync(r => r.ReceiptNumber == receiptNumber, ct))
        {
            return Conflict(new ProblemDetails { Title = "Receipt number already exists.", Status = 409 });
        }

        var receipt = new GoodsReceipt
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            LocationId = req.LocationId,
            SupplierId = req.SupplierId,
            ReceiptNumber = receiptNumber,
            ReceivedAt = DateTime.UtcNow,
            ReceivedBy = tenantContext.UserId ?? 0,
            CreatedBy = tenantContext.UserEmail
        };

        await using var transaction = await stockDb.Database.BeginTransactionAsync(ct);
        stockDb.GoodsReceipts.Add(receipt);
        await stockDb.SaveChangesAsync(ct);

        foreach (var line in req.Lines.Where(l => l.Quantity > 0))
        {
            stockDb.GoodsReceiptLines.Add(new GoodsReceiptLine
            {
                OrganizationId = tenantContext.OrganizationId.Value,
                ReceiptId = receipt.Id,
                ItemId = line.ItemId,
                Quantity = line.Quantity,
                UnitCost = line.UnitCost,
                CreatedBy = tenantContext.UserEmail
            });

            var balance = await GetOrCreateBalanceAsync(line.ItemId, req.LocationId, ct);
            balance.Quantity += line.Quantity;
            AddMovement(line.ItemId, req.LocationId, StockMovementType.Receive, line.Quantity, "GoodsReceipt", receipt.Id, $"Received {receiptNumber}");
        }

        if (await TrySaveWithConcurrencyAsync(ct) is { } conflict)
        {
            await transaction.RollbackAsync(ct);
            return conflict;
        }

        await transaction.CommitAsync(ct);

        await auditWriter.WriteAsync(receipt.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Stock.Received", "GoodsReceipt", receipt.Id.ToString(), $"Number={receipt.ReceiptNumber},Lines={req.Lines.Count}", ct: ct);
        return Ok(new { Receipt = receipt, Lines = req.Lines });
    }

    [HttpPost("issues")]
    [RequirePermission(PermissionNames.StockWrite)]
    public async Task<IActionResult> Issue([FromBody] IssueStockRequest req, CancellationToken ct)
    {
        if (req.Quantity <= 0)
        {
            return BadRequest(new ProblemDetails { Title = "Quantity must be greater than zero.", Status = 400 });
        }

        var balance = await stockDb.StockBalances.FirstOrDefaultAsync(b => b.ItemId == req.ItemId && b.LocationId == req.LocationId, ct);
        if (balance is null)
        {
            return NotFound(new ProblemDetails { Title = "Stock balance not found for this item and location.", Status = 404 });
        }
        if (balance.Quantity - balance.ReservedQty < req.Quantity)
        {
            return Conflict(new ProblemDetails { Title = "Not enough available stock to issue.", Status = 409 });
        }

        balance.Quantity -= req.Quantity;
        AddMovement(req.ItemId, req.LocationId, StockMovementType.Issue, -req.Quantity, "ManualIssue", null, req.Note);

        if (await TrySaveWithConcurrencyAsync(ct) is { } conflict)
        {
            return conflict;
        }

        await auditWriter.WriteAsync(balance.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Stock.Issued", "StockBalance", balance.Id.ToString(), $"Item={req.ItemId},Qty={req.Quantity}", ct: ct);
        return Ok(new { balance.Id, balance.ItemId, balance.LocationId, OnHandQty = balance.Quantity, balance.ReservedQty });
    }

    [HttpPost("adjustments")]
    [RequirePermission(PermissionNames.StockWrite)]
    public async Task<IActionResult> Adjust([FromBody] AdjustStockRequest req, CancellationToken ct)
    {
        if (req.QuantityDelta == 0)
        {
            return BadRequest(new ProblemDetails { Title = "Adjustment quantity must not be zero.", Status = 400 });
        }

        var balance = await GetOrCreateBalanceAsync(req.ItemId, req.LocationId, ct);
        if (balance.Quantity + req.QuantityDelta < 0)
        {
            return Conflict(new ProblemDetails { Title = "Adjustment would make the balance negative.", Status = 409 });
        }

        balance.Quantity += req.QuantityDelta;
        AddMovement(req.ItemId, req.LocationId, StockMovementType.Adjust, req.QuantityDelta, "ManualAdjustment", null, req.Note);

        if (await TrySaveWithConcurrencyAsync(ct) is { } conflict)
        {
            return conflict;
        }

        await auditWriter.WriteAsync(balance.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Stock.Adjusted", "StockBalance", balance.Id.ToString(), $"Item={req.ItemId},Delta={req.QuantityDelta}", ct: ct);
        return Ok(new { balance.Id, balance.ItemId, balance.LocationId, OnHandQty = balance.Quantity, balance.ReservedQty });
    }

    [HttpPost("transfers")]
    [RequirePermission(PermissionNames.StockWrite)]
    public async Task<IActionResult> Transfer([FromBody] TransferStockRequest req, CancellationToken ct)
    {
        if (req.Quantity <= 0)
        {
            return BadRequest(new ProblemDetails { Title = "Quantity must be greater than zero.", Status = 400 });
        }
        if (req.FromLocationId == req.ToLocationId)
        {
            return BadRequest(new ProblemDetails { Title = "Source and destination must differ.", Status = 400 });
        }

        var from = await stockDb.StockBalances.FirstOrDefaultAsync(b => b.ItemId == req.ItemId && b.LocationId == req.FromLocationId, ct);
        if (from is null || from.Quantity - from.ReservedQty < req.Quantity)
        {
            return Conflict(new ProblemDetails { Title = "Not enough available stock at the source location.", Status = 409 });
        }

        var to = await GetOrCreateBalanceAsync(req.ItemId, req.ToLocationId, ct);
        from.Quantity -= req.Quantity;
        to.Quantity += req.Quantity;

        AddMovement(req.ItemId, req.FromLocationId, StockMovementType.TransferOut, -req.Quantity, "ManualTransfer", null, req.Note);
        AddMovement(req.ItemId, req.ToLocationId, StockMovementType.TransferIn, req.Quantity, "ManualTransfer", null, req.Note);

        if (await TrySaveWithConcurrencyAsync(ct) is { } conflict)
        {
            return conflict;
        }

        await auditWriter.WriteAsync(from.OrganizationId, tenantContext.UserId, tenantContext.UserEmail, "Stock.Transferred", "StockBalance", from.Id.ToString(), $"Item={req.ItemId},From={req.FromLocationId},To={req.ToLocationId},Qty={req.Quantity}", ct: ct);
        return Ok(new { From = new { from.Id, from.ItemId, from.LocationId, OnHandQty = from.Quantity }, To = new { to.Id, to.ItemId, to.LocationId, OnHandQty = to.Quantity } });
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private async Task<StockBalance> GetOrCreateBalanceAsync(long itemId, long locationId, CancellationToken ct)
    {
        var local = stockDb.StockBalances.Local
            .FirstOrDefault(b => b.ItemId == itemId && b.LocationId == locationId);
        if (local is not null) return local;

        var balance = await stockDb.StockBalances.FirstOrDefaultAsync(b => b.ItemId == itemId && b.LocationId == locationId, ct);
        if (balance is not null) return balance;

        balance = new StockBalance
        {
            OrganizationId = tenantContext.OrganizationId ?? 0,
            ItemId = itemId,
            LocationId = locationId,
            Quantity = 0,
            ReservedQty = 0,
            CreatedBy = tenantContext.UserEmail
        };
        stockDb.StockBalances.Add(balance);
        return balance;
    }

    private void AddMovement(long itemId, long locationId, StockMovementType type, decimal quantity, string referenceType, long? referenceId, string note) =>
        stockDb.StockMovements.Add(new StockMovement
        {
            OrganizationId = tenantContext.OrganizationId ?? 0,
            ItemId = itemId,
            LocationId = locationId,
            MovementType = type,
            Quantity = quantity,
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            Note = note,
            CreatedBy = tenantContext.UserEmail
        });

    private async Task<IActionResult?> TrySaveWithConcurrencyAsync(CancellationToken ct)
    {
        try
        {
            await stockDb.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new ProblemDetails
            {
                Title = "The stock balance changed in another session. Reload and try again.",
                Status = 409
            });
        }
    }

    private async Task<bool> IsLocationAllowedAsync(long locationId, CancellationToken ct)
    {
        if (tenantContext.ScopedUnitIds.Count == 0) return true;
        return await orgDb.Locations.AnyAsync(l => l.Id == locationId && tenantContext.ScopedUnitIds.Contains(l.OrgUnitId), ct);
    }

    private async Task<List<long>> GetScopedLocationIdsAsync(CancellationToken ct)
    {
        if (tenantContext.ScopedUnitIds.Count == 0) return [];
        return await orgDb.Locations.AsNoTracking()
            .Where(l => tenantContext.ScopedUnitIds.Contains(l.OrgUnitId))
            .Select(l => l.Id)
            .ToListAsync(ct);
    }
}
