using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Events;
using SupplyFlow.BuildingBlocks.Infrastructure.Events;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Audit.Infrastructure;

namespace SupplyFlow.Api.Messaging;

public sealed class OutboxDispatcher(
    IServiceScopeFactory scopeFactory,
    OutboxOptions options,
    ILogger<OutboxDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessBatchAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Outbox dispatch pass failed; will retry.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, options.PollSeconds)), stoppingToken);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private async Task ProcessBatchAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AuditDbContext>();
        var tenantContext = sp.GetRequiredService<MutableTenantContext>();
        var bus = sp.GetRequiredService<InProcessModuleEventBus>();

        var messages = await db.OutboxMessages
            .Where(m => m.ProcessedAt == null)
            .OrderBy(m => m.Id)
            .Take(Math.Max(1, options.BatchSize))
            .ToListAsync(ct);

        if (messages.Count == 0)
        {
            return;
        }

        foreach (var message in messages)
        {
            try
            {
                var eventType = ModuleEventCatalog.Resolve(message.EventType);
                if (eventType is not null &&
                    JsonSerializer.Deserialize(message.Payload, eventType, new JsonSerializerOptions(JsonSerializerDefaults.Web)) is IModuleEvent moduleEvent)
                {
                    // Handlers run outside HTTP: give them the organization of the event.
                    tenantContext.SetSystemMigrationScope(message.OrganizationId);
                    await bus.PublishAsync(moduleEvent, ct);
                }

                message.ProcessedAt = DateTime.UtcNow;
            }
            catch (Exception ex)
            {
                // Leave ProcessedAt null so the message is retried on the next pass.
                logger.LogError(ex, "Outbox message {Id} ({Event}) failed.", message.Id, message.EventType);
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
