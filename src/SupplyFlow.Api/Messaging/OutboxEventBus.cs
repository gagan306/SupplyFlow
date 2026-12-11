using System.Text.Json;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Application.Events;
using SupplyFlow.Modules.Audit.Domain;
using SupplyFlow.Modules.Audit.Infrastructure;

namespace SupplyFlow.Api.Messaging;

// Writes integration events to platform.OutboxMessages instead of dispatching them
// inline. A background dispatcher delivers them, so a lost notification never loses
// the event and a failing notification never breaks the business transaction.
public sealed class OutboxEventBus(
    AuditDbContext outboxDb,
    ITenantContext tenantContext,
    ILogger<OutboxEventBus> logger) : IModuleEventBus
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task PublishAsync<TEvent>(TEvent moduleEvent, CancellationToken cancellationToken = default)
        where TEvent : IModuleEvent =>
        StoreAsync(moduleEvent, typeof(TEvent), cancellationToken);

    public Task PublishAsync(IModuleEvent moduleEvent, CancellationToken cancellationToken = default) =>
        StoreAsync(moduleEvent, moduleEvent.GetType(), cancellationToken);

    private async Task StoreAsync(IModuleEvent moduleEvent, Type eventType, CancellationToken ct)
    {
        try
        {
            outboxDb.OutboxMessages.Add(new OutboxMessage
            {
                OrganizationId = tenantContext.OrganizationId,
                EventType = eventType.FullName ?? eventType.Name,
                Payload = JsonSerializer.Serialize(moduleEvent, eventType, Json),
                CreatedBy = string.IsNullOrWhiteSpace(tenantContext.UserEmail) ? "system" : tenantContext.UserEmail
            });
            await outboxDb.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            // Downstream reactions must never break the originating business operation.
            logger.LogWarning(ex, "Could not enqueue {Event} in the outbox.", eventType.Name);
        }
    }
}
