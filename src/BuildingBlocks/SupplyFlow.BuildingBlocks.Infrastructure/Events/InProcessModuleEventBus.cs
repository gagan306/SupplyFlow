using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SupplyFlow.BuildingBlocks.Application.Events;

namespace SupplyFlow.BuildingBlocks.Infrastructure.Events;

public sealed class InProcessModuleEventBus(
    IServiceProvider serviceProvider,
    ILogger<InProcessModuleEventBus> logger) : IModuleEventBus
{
    public async Task PublishAsync<TEvent>(TEvent moduleEvent, CancellationToken cancellationToken = default)
        where TEvent : IModuleEvent
    {
        var handlers = serviceProvider.GetServices<IModuleEventHandler<TEvent>>();
        foreach (var handler in handlers)
        {
            try
            {
                await handler.HandleAsync(moduleEvent, cancellationToken);
            }
            catch (Exception ex)
            {
                // Per architecture rules: downstream reactions (such as notifications)
                // must never break the originating business transaction.
                logger.LogError(ex, "Module event handler {Handler} failed for event {Event}",
                    handler.GetType().Name, typeof(TEvent).Name);
            }
        }
    }
}
