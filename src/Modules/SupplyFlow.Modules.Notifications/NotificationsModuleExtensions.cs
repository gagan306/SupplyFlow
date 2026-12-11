using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Application.Events;
using SupplyFlow.BuildingBlocks.Application.Notifications;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Notifications.EventHandlers;
using SupplyFlow.Modules.Notifications.Infrastructure;

namespace SupplyFlow.Modules.Notifications;

public sealed class NotificationOverviewReader(NotifyDbContext db) : INotificationOverviewReader
{
    public async Task<NotificationOverviewDto> GetOverviewAsync(
        long? organizationId,
        long? userId,
        CancellationToken ct)
    {
        var unreadQuery = db.Notifications.AsNoTracking().Where(n => !n.IsRead);
        if (userId.HasValue)
        {
            unreadQuery = unreadQuery.Where(n => n.UserId == userId.Value);
        }
        var unread = await unreadQuery.CountAsync(ct);

        var conversations = userId.HasValue
            ? await db.ConversationMembers.AsNoTracking().CountAsync(m => m.UserId == userId.Value, ct)
            : await db.Conversations.AsNoTracking().CountAsync(ct);

        return new NotificationOverviewDto(unread, conversations);
    }
}

public static class NotificationsModuleExtensions
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<NotifyDbContext>(configuration, NotifyDbContext.Schema);
        services.AddScoped<INotificationOverviewReader, NotificationOverviewReader>();

        // Realtime push is provided by the host (SignalR); headless runs get a no-op.
        services.TryAddSingleton<IRealtimeNotifier, NoOpRealtimeNotifier>();

        // Event-driven notifications and request chat threads.
        services.AddScoped<IModuleEventHandler<LoanCheckedOutEvent>, LoanCheckedOutNotificationHandler>();
        services.AddScoped<IModuleEventHandler<LoanReturnedEvent>, LoanReturnedNotificationHandler>();
        services.AddScoped<IModuleEventHandler<LoanOverdueEvent>, LoanOverdueNotificationHandler>();
        services.AddScoped<IModuleEventHandler<SupplyRequestSubmittedEvent>, SupplyRequestSubmittedNotificationHandler>();
        services.AddScoped<IModuleEventHandler<SupplyRequestDecidedEvent>, SupplyRequestDecidedNotificationHandler>();
        services.AddScoped<IModuleEventHandler<SupplyRequestDispatchedEvent>, SupplyRequestDispatchedNotificationHandler>();
        services.AddScoped<IModuleEventHandler<SupplyRequestReceivedEvent>, SupplyRequestReceivedNotificationHandler>();
        services.AddScoped<IModuleEventHandler<LowStockDetectedEvent>, LowStockNotificationHandler>();
        services.AddScoped<IModuleEventHandler<ChatMessageSentEvent>, ChatMessageRealtimeHandler>();

        return services;
    }
}
