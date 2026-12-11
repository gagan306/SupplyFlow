using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Events;
using SupplyFlow.BuildingBlocks.Application.Identity;
using SupplyFlow.BuildingBlocks.Application.Notifications;
using SupplyFlow.Modules.Notifications.Domain;
using SupplyFlow.Modules.Notifications.Infrastructure;

namespace SupplyFlow.Modules.Notifications.EventHandlers;

// Every handler reacts to an integration event. Handlers must never break the business
// operation that raised the event; the in-process event bus already isolates failures.

internal static class NotificationWriter
{
    public static async Task CreateAsync(
        NotifyDbContext db,
        IRealtimeNotifier notifier,
        long organizationId,
        long userId,
        string type,
        string title,
        string body,
        string? linkType,
        long? linkId,
        CancellationToken ct)
    {
        var muted = await db.NotificationPreferences
            .AnyAsync(p => p.UserId == userId && !p.IsEnabled &&
                           (p.Type == type || type.StartsWith(p.Type)), ct);
        if (muted)
        {
            return;
        }

        var notification = new Notification
        {
            OrganizationId = organizationId,
            UserId = userId,
            Type = type,
            Title = title,
            Body = body,
            LinkType = linkType,
            LinkId = linkId,
            CreatedBy = "system"
        };

        db.Notifications.Add(notification);
        await db.SaveChangesAsync(ct);

        await notifier.NotifyUserAsync(
            userId,
            new RealtimeNotification(type, title, body, linkType, linkId, notification.CreatedAt),
            ct);
    }

    public static async Task<Conversation> EnsureRequestThreadAsync(
        NotifyDbContext db,
        long organizationId,
        long requestId,
        string requestNumber,
        long requesterId,
        CancellationToken ct)
    {
        var conversation = await db.Conversations
            .FirstOrDefaultAsync(c => c.RequestId == requestId, ct);

        if (conversation is null)
        {
            conversation = new Conversation
            {
                OrganizationId = organizationId,
                ConversationType = ConversationType.RequestThread,
                Title = $"Request {requestNumber}",
                RequestId = requestId,
                CreatedBy = "system"
            };
            db.Conversations.Add(conversation);
            await db.SaveChangesAsync(ct);
        }

        await EnsureMemberAsync(db, conversation, requesterId, ct);
        return conversation;
    }

    public static async Task EnsureMemberAsync(
        NotifyDbContext db,
        Conversation conversation,
        long userId,
        CancellationToken ct)
    {
        var exists = await db.ConversationMembers
            .AnyAsync(m => m.ConversationId == conversation.Id && m.UserId == userId, ct);
        if (!exists)
        {
            db.ConversationMembers.Add(new ConversationMember
            {
                OrganizationId = conversation.OrganizationId,
                ConversationId = conversation.Id,
                UserId = userId,
                CreatedBy = "system"
            });
            await db.SaveChangesAsync(ct);
        }
    }
}

public sealed class LoanCheckedOutNotificationHandler(NotifyDbContext db, IRealtimeNotifier notifier)
    : IModuleEventHandler<LoanCheckedOutEvent>
{
    public Task HandleAsync(LoanCheckedOutEvent e, CancellationToken ct = default) =>
        NotificationWriter.CreateAsync(
            db, notifier, e.OrganizationId, e.BorrowerUserId, "AssetCheckedOut",
            "Item checked out",
            $"{e.AssetTag} is due on {e.DueAt:ddd d MMM yyyy}.",
            "Loan", e.LoanId, ct);
}

public sealed class LoanReturnedNotificationHandler(NotifyDbContext db, IRealtimeNotifier notifier)
    : IModuleEventHandler<LoanReturnedEvent>
{
    public Task HandleAsync(LoanReturnedEvent e, CancellationToken ct = default) =>
        NotificationWriter.CreateAsync(
            db, notifier, e.OrganizationId, e.BorrowerUserId, "AssetReturned",
            "Item returned",
            $"{e.AssetTag} was returned in {e.ConditionIn} condition.",
            "Loan", e.LoanId, ct);
}

public sealed class LoanOverdueNotificationHandler(NotifyDbContext db, IRealtimeNotifier notifier)
    : IModuleEventHandler<LoanOverdueEvent>
{
    public Task HandleAsync(LoanOverdueEvent e, CancellationToken ct = default) =>
        NotificationWriter.CreateAsync(
            db, notifier, e.OrganizationId, e.BorrowerUserId, "LoanOverdue",
            "Item overdue",
            $"{e.AssetTag} was due on {e.DueAt:ddd d MMM yyyy}. Please return it.",
            "Loan", e.LoanId, ct);
}

public sealed class SupplyRequestSubmittedNotificationHandler(
    NotifyDbContext db,
    IRealtimeNotifier notifier,
    IUserDirectory userDirectory)
    : IModuleEventHandler<SupplyRequestSubmittedEvent>
{
    public async Task HandleAsync(SupplyRequestSubmittedEvent e, CancellationToken ct = default)
    {
        await NotificationWriter.EnsureRequestThreadAsync(
            db, e.OrganizationId, e.RequestId, e.RequestNumber, e.RequestedBy, ct);

        var approverIds = await userDirectory.GetActiveUserIdsInUnitAsync(
            e.OrganizationId, e.SupplyingUnitId, ct);

        foreach (var approverId in approverIds.Where(id => id != e.RequestedBy).Distinct())
        {
            await NotificationWriter.CreateAsync(
                db, notifier, e.OrganizationId, approverId, "SupplyRequestSubmitted",
                "Approval needed",
                $"{e.RequestNumber} with {e.LineCount} line(s) is waiting for your decision.",
                "SupplyRequest", e.RequestId, ct);
        }
    }
}

public sealed class SupplyRequestDecidedNotificationHandler(NotifyDbContext db, IRealtimeNotifier notifier)
    : IModuleEventHandler<SupplyRequestDecidedEvent>
{
    public async Task HandleAsync(SupplyRequestDecidedEvent e, CancellationToken ct = default)
    {
        var conversation = await db.Conversations.FirstOrDefaultAsync(c => c.RequestId == e.RequestId, ct);
        if (conversation is not null)
        {
            await NotificationWriter.EnsureMemberAsync(db, conversation, e.ApproverId, ct);
        }

        var (title, body) = e.Decision switch
        {
            "Approved" => ("Request approved", $"{e.RequestNumber} was fully approved."),
            "Partial" => ("Request partly approved", $"{e.RequestNumber} was approved for fewer items."),
            "Rejected" => ("Request rejected", $"{e.RequestNumber} was rejected. {e.Comment}".Trim()),
            "Escalated" => ("Request escalated", $"{e.RequestNumber} was passed to the next level."),
            _ => ("Request updated", $"{e.RequestNumber}: {e.Decision}")
        };

        await NotificationWriter.CreateAsync(
            db, notifier, e.OrganizationId, e.RequesterId, $"SupplyRequest{e.Decision}",
            title, body, "SupplyRequest", e.RequestId, ct);
    }
}

public sealed class SupplyRequestDispatchedNotificationHandler(NotifyDbContext db, IRealtimeNotifier notifier)
    : IModuleEventHandler<SupplyRequestDispatchedEvent>
{
    public Task HandleAsync(SupplyRequestDispatchedEvent e, CancellationToken ct = default) =>
        NotificationWriter.CreateAsync(
            db, notifier, e.OrganizationId, e.RequesterId, "ShipmentDispatched",
            "Supplies on the way",
            $"{e.RequestNumber}: {e.LineCount} line(s) were dispatched to your unit.",
            "SupplyRequest", e.RequestId, ct);
}

public sealed class SupplyRequestReceivedNotificationHandler(NotifyDbContext db, IRealtimeNotifier notifier)
    : IModuleEventHandler<SupplyRequestReceivedEvent>
{
    public Task HandleAsync(SupplyRequestReceivedEvent e, CancellationToken ct = default) =>
        NotificationWriter.CreateAsync(
            db, notifier, e.OrganizationId, e.RequesterId, "ShipmentReceived",
            "Supplies received",
            $"{e.RequestNumber} was received and the request is complete.",
            "SupplyRequest", e.RequestId, ct);
}

public sealed class LowStockNotificationHandler(NotifyDbContext db, IRealtimeNotifier notifier)
    : IModuleEventHandler<LowStockDetectedEvent>
{
    public async Task HandleAsync(LowStockDetectedEvent e, CancellationToken ct = default)
    {
        var since = DateTime.UtcNow.AddHours(-24);
        foreach (var userId in e.RecipientUserIds.Distinct())
        {
            // One low-stock alert per user/item/day keeps the nightly job from spamming.
            var alreadySent = await db.Notifications.AnyAsync(n =>
                n.UserId == userId && n.Type == "LowStock" && n.LinkId == e.ItemId && n.CreatedAt >= since, ct);
            if (alreadySent) continue;

            await NotificationWriter.CreateAsync(
                db, notifier, e.OrganizationId, userId, "LowStock",
                "Low stock",
                $"Item #{e.ItemId} at location #{e.LocationId} has {e.AvailableQty} left (reorder level {e.ReorderLevel}).",
                "Stock", e.ItemId, ct);
        }
    }
}

public sealed class ChatMessageRealtimeHandler(IRealtimeNotifier notifier)
    : IModuleEventHandler<ChatMessageSentEvent>
{
    public Task HandleAsync(ChatMessageSentEvent e, CancellationToken ct = default) =>
        notifier.NotifyConversationAsync(
            e.ConversationId,
            new RealtimeChatMessage(e.ConversationId, e.SenderId, e.SenderName, e.Body, e.OccurredAtUtc),
            ct);
}
