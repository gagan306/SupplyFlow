using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Application.Events;
using SupplyFlow.BuildingBlocks.Domain.Security;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Notifications.Domain;
using SupplyFlow.Modules.Notifications.Infrastructure;

namespace SupplyFlow.Api.Controllers;

[ApiController]
[Route("api/v1/notifications")]
[Authorize]
public sealed class NotificationsController(NotifyDbContext db, ITenantContext tenantContext, IModuleEventBus eventBus) : ControllerBase
{
    public sealed record PreferenceRequest(string Type, bool IsEnabled);
    public sealed record CreateConversationRequest(ConversationType ConversationType, string Title, long? RequestId, IReadOnlyList<long>? MemberUserIds);
    public sealed record CreateMessageRequest(string Body);
    public sealed record UpdateMessageRequest(string Body);

    // ------------------------------------------------------------------
    // Notifications
    // ------------------------------------------------------------------

    [HttpGet]
    [RequirePermission(PermissionNames.NotificationsRead)]
    public async Task<IActionResult> GetMyNotifications([FromQuery] bool unreadOnly = false, CancellationToken ct = default)
    {
        if (!tenantContext.UserId.HasValue) return Unauthorized();

        var query = db.Notifications.AsNoTracking().Where(n => n.UserId == tenantContext.UserId.Value);
        if (unreadOnly)
        {
            query = query.Where(n => !n.IsRead);
        }

        var list = await query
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

    [HttpPost("read-all")]
    [RequirePermission(PermissionNames.NotificationsRead)]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue) return Unauthorized();

        var unread = await db.Notifications
            .Where(n => n.UserId == tenantContext.UserId.Value && !n.IsRead)
            .ToListAsync(ct);
        foreach (var item in unread)
        {
            item.IsRead = true;
            item.ReadAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        return Ok(new { Marked = unread.Count });
    }

    [HttpDelete("{id:long}")]
    [RequirePermission(PermissionNames.NotificationsRead)]
    public async Task<IActionResult> DeleteNotification(long id, CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue) return Unauthorized();
        var item = await db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.UserId == tenantContext.UserId.Value, ct);
        if (item is null) return NotFound();

        db.Notifications.Remove(item);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Preferences
    // ------------------------------------------------------------------

    [HttpGet("preferences")]
    [RequirePermission(PermissionNames.NotificationsRead)]
    public async Task<IActionResult> GetPreferences(CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue) return Unauthorized();
        var list = await db.NotificationPreferences.AsNoTracking()
            .Where(p => p.UserId == tenantContext.UserId.Value)
            .OrderBy(p => p.Type)
            .ToListAsync(ct);
        return Ok(list);
    }

    [HttpPut("preferences")]
    [RequirePermission(PermissionNames.NotificationsRead)]
    public async Task<IActionResult> UpsertPreference([FromBody] PreferenceRequest req, CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue || !tenantContext.OrganizationId.HasValue) return Unauthorized();

        var type = req.Type.Trim();
        var pref = await db.NotificationPreferences
            .FirstOrDefaultAsync(p => p.UserId == tenantContext.UserId.Value && p.Type == type, ct);
        if (pref is null)
        {
            pref = new NotificationPreference
            {
                OrganizationId = tenantContext.OrganizationId.Value,
                UserId = tenantContext.UserId.Value,
                Type = type,
                IsEnabled = req.IsEnabled,
                CreatedBy = tenantContext.UserEmail
            };
            db.NotificationPreferences.Add(pref);
        }
        else
        {
            pref.IsEnabled = req.IsEnabled;
        }

        await db.SaveChangesAsync(ct);
        return Ok(pref);
    }

    // ------------------------------------------------------------------
    // Conversations
    // ------------------------------------------------------------------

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

    [HttpGet("conversations/{id:long}")]
    [RequirePermission(PermissionNames.NotificationsRead)]
    public async Task<IActionResult> GetConversation(long id, CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue) return Unauthorized();
        if (!await IsMemberAsync(id, ct)) return Forbid();

        var conversation = await db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (conversation is null) return NotFound();

        var members = await db.ConversationMembers.AsNoTracking().Where(m => m.ConversationId == id).ToListAsync(ct);
        return Ok(new { Conversation = conversation, Members = members });
    }

    [HttpPost("conversations")]
    [RequirePermission(PermissionNames.NotificationsChat)]
    public async Task<IActionResult> CreateConversation([FromBody] CreateConversationRequest req, CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue || !tenantContext.OrganizationId.HasValue) return Unauthorized();
        if (string.IsNullOrWhiteSpace(req.Title))
        {
            return BadRequest(new ProblemDetails { Title = "A conversation title is required.", Status = 400 });
        }

        var conversation = new Conversation
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            ConversationType = req.ConversationType,
            Title = req.Title.Trim(),
            RequestId = req.RequestId,
            CreatedBy = tenantContext.UserEmail
        };
        db.Conversations.Add(conversation);
        await db.SaveChangesAsync(ct);

        var memberIds = (req.MemberUserIds ?? [])
            .Append(tenantContext.UserId.Value)
            .Distinct()
            .ToList();

        foreach (var memberId in memberIds)
        {
            db.ConversationMembers.Add(new ConversationMember
            {
                OrganizationId = conversation.OrganizationId,
                ConversationId = conversation.Id,
                UserId = memberId,
                CreatedBy = tenantContext.UserEmail
            });
        }
        await db.SaveChangesAsync(ct);

        return Ok(conversation);
    }

    [HttpDelete("conversations/{id:long}")]
    [RequirePermission(PermissionNames.NotificationsChat)]
    public async Task<IActionResult> DeleteConversation(long id, CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue) return Unauthorized();
        if (!await IsMemberAsync(id, ct)) return Forbid();

        var conversation = await db.Conversations.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (conversation is null) return NotFound();

        var canDelete = conversation.CreatedBy == tenantContext.UserEmail ||
                        tenantContext.Roles.Contains("OrganizationAdmin") ||
                        tenantContext.Roles.Contains("PlatformAdmin");
        if (!canDelete) return Forbid();

        conversation.IsDeleted = true;
        var members = await db.ConversationMembers.Where(m => m.ConversationId == id).ToListAsync(ct);
        db.ConversationMembers.RemoveRange(members);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("conversations/{id:long}/read")]
    [RequirePermission(PermissionNames.NotificationsRead)]
    public async Task<IActionResult> MarkConversationRead(long id, CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue) return Unauthorized();

        var member = await db.ConversationMembers
            .FirstOrDefaultAsync(m => m.ConversationId == id && m.UserId == tenantContext.UserId.Value, ct);
        if (member is null) return Forbid();

        member.LastReadAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ------------------------------------------------------------------
    // Messages
    // ------------------------------------------------------------------

    [HttpGet("conversations/{id:long}/messages")]
    [RequirePermission(PermissionNames.NotificationsRead)]
    public async Task<IActionResult> GetMessages(long id, CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue) return Unauthorized();
        if (!await IsMemberAsync(id, ct)) return Forbid();

        var messages = await db.Messages.AsNoTracking()
            .Where(m => m.ConversationId == id && !m.IsDeleted)
            .OrderBy(m => m.SentAt)
            .Take(200)
            .ToListAsync(ct);
        return Ok(messages);
    }

    [HttpPost("conversations/{id:long}/messages")]
    [RequirePermission(PermissionNames.NotificationsChat)]
    public async Task<IActionResult> SendMessage(long id, [FromBody] CreateMessageRequest req, CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue || !tenantContext.OrganizationId.HasValue) return Unauthorized();
        if (!await IsMemberAsync(id, ct)) return Forbid();
        if (string.IsNullOrWhiteSpace(req.Body))
        {
            return BadRequest(new ProblemDetails { Title = "Message body is required.", Status = 400 });
        }

        var message = new Message
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            ConversationId = id,
            SenderId = tenantContext.UserId.Value,
            Body = req.Body.Trim(),
            SentAt = DateTime.UtcNow,
            CreatedBy = tenantContext.UserEmail
        };
        db.Messages.Add(message);
        await db.SaveChangesAsync(ct);

        await eventBus.PublishAsync(new ChatMessageSentEvent(
            message.OrganizationId, id, message.SenderId,
            tenantContext.FullName, message.Body, message.SentAt), ct);

        return Ok(message);
    }

    [HttpPut("messages/{id:long}")]
    [RequirePermission(PermissionNames.NotificationsChat)]
    public async Task<IActionResult> UpdateMessage(long id, [FromBody] UpdateMessageRequest req, CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue) return Unauthorized();
        var message = await db.Messages.FirstOrDefaultAsync(m => m.Id == id && !m.IsDeleted, ct);
        if (message is null) return NotFound();
        if (message.SenderId != tenantContext.UserId.Value) return Forbid();
        if (string.IsNullOrWhiteSpace(req.Body))
        {
            return BadRequest(new ProblemDetails { Title = "Message body is required.", Status = 400 });
        }

        message.Body = req.Body.Trim();
        message.EditedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(message);
    }

    [HttpDelete("messages/{id:long}")]
    [RequirePermission(PermissionNames.NotificationsChat)]
    public async Task<IActionResult> DeleteMessage(long id, CancellationToken ct)
    {
        if (!tenantContext.UserId.HasValue) return Unauthorized();
        var message = await db.Messages.FirstOrDefaultAsync(m => m.Id == id && !m.IsDeleted, ct);
        if (message is null) return NotFound();
        if (message.SenderId != tenantContext.UserId.Value) return Forbid();

        message.IsDeleted = true;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<bool> IsMemberAsync(long conversationId, CancellationToken ct) =>
        tenantContext.UserId.HasValue &&
        await db.ConversationMembers.AnyAsync(m => m.ConversationId == conversationId && m.UserId == tenantContext.UserId.Value, ct);
}
