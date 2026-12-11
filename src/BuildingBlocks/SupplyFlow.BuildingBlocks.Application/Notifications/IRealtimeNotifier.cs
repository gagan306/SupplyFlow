namespace SupplyFlow.BuildingBlocks.Application.Notifications;

// Push abstraction implemented by the API host (SignalR). Notifications and Messaging
// never reference the web framework directly, so the module can run headless (jobs, tests).

public sealed record RealtimeNotification(
    string Type,
    string Title,
    string Body,
    string? LinkType,
    long? LinkId,
    DateTime CreatedAtUtc);

public sealed record RealtimeChatMessage(
    long ConversationId,
    long SenderId,
    string SenderName,
    string Body,
    DateTime SentAtUtc);

public interface IRealtimeNotifier
{
    Task NotifyUserAsync(long userId, RealtimeNotification notification, CancellationToken ct = default);

    Task NotifyConversationAsync(long conversationId, RealtimeChatMessage message, CancellationToken ct = default);
}

public sealed class NoOpRealtimeNotifier : IRealtimeNotifier
{
    public Task NotifyUserAsync(long userId, RealtimeNotification notification, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task NotifyConversationAsync(long conversationId, RealtimeChatMessage message, CancellationToken ct = default) =>
        Task.CompletedTask;
}
