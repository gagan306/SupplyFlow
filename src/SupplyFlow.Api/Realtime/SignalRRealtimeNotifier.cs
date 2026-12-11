using Microsoft.AspNetCore.SignalR;
using SupplyFlow.Api.Hubs;
using SupplyFlow.BuildingBlocks.Application.Notifications;

namespace SupplyFlow.Api.Realtime;

public sealed class SignalRRealtimeNotifier(IHubContext<NotificationsHub> hub) : IRealtimeNotifier
{
    public Task NotifyUserAsync(long userId, RealtimeNotification notification, CancellationToken ct = default) =>
        hub.Clients.Group(NotificationsHub.UserGroup(userId)).SendAsync("notification", notification, ct);

    public Task NotifyConversationAsync(long conversationId, RealtimeChatMessage message, CancellationToken ct = default) =>
        hub.Clients.Group(NotificationsHub.ConversationGroup(conversationId)).SendAsync("chatMessage", message, ct);
}
