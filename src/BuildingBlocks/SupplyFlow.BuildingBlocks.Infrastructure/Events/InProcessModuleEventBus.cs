using System.Reflection;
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
            await SafeHandleAsync(
                () => handler.HandleAsync(moduleEvent, cancellationToken),
                handler.GetType().Name,
                typeof(TEvent).Name);
        }
    }

    public async Task PublishAsync(IModuleEvent moduleEvent, CancellationToken cancellationToken = default)
    {
        var handlerType = typeof(IModuleEventHandler<>).MakeGenericType(moduleEvent.GetType());
        var handleMethod = handlerType.GetMethod(nameof(IModuleEventHandler<IModuleEvent>.HandleAsync))!;

        foreach (var handler in serviceProvider.GetServices(handlerType))
        {
            if (handler is null) continue;
            var handlerName = handler.GetType().Name;
            await SafeHandleAsync(
                () => (Task)handleMethod.Invoke(handler, [moduleEvent, cancellationToken])!,
                handlerName,
                moduleEvent.GetType().Name);
        }
    }

    private async Task SafeHandleAsync(Func<Task> action, string handlerName, string eventName)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            // Per architecture rules: downstream reactions (such as notifications)
            // must never break the originating business transaction.
            logger.LogError(ex, "Module event handler {Handler} failed for event {Event}", handlerName, eventName);
        }
    }
}
