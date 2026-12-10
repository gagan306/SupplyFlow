using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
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
        return services;
    }
}
