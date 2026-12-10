using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Notifications.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/notifications")]
[Authorize]
public sealed class NotificationsController(NotifyDbContext db, ITenantContext tenantContext) : ControllerBase
{
    [HttpGet]
    [RequirePermission(PermissionNames.NotificationsRead)]
    public async Task<IActionResult> GetMyNotifications(CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue) return Unauthorized();

        var list = await db.Notifications.AsNoTracking()
            .Where(n => n.UserId == tenantContext.UserId.Value)
            .OrderByDescending(n => n.CreatedAt)
            .Take(50)
            .ToListAsync(ct);

        return Ok(list);
    }

    [HttpPost("{id:long}/read")]
    [RequirePermission(PermissionNames.NotificationsRead)]
    public async Task<IActionResult> MarkRead(long id, CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue) return Unauthorized();
        var item = await db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.UserId == tenantContext.UserId.Value, ct);
        if (item is null) return NotFound();

        if (!item.IsRead)
        {
            item.IsRead = true;
            item.ReadAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }

        return NoContent();
    }

    [HttpGet("conversations")]
    [RequirePermission(PermissionNames.NotificationsRead)]
    public async Task<IActionResult> GetConversations(CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue) return Unauthorized();

        var memberConvIds = await db.ConversationMembers.AsNoTracking()
            .Where(m => m.UserId == tenantContext.UserId.Value)
            .Select(m => m.ConversationId)
            .ToListAsync(ct);

        var conversations = await db.Conversations.AsNoTracking()
            .Where(c => memberConvIds.Contains(c.Id))
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        return Ok(conversations);
    }
}
