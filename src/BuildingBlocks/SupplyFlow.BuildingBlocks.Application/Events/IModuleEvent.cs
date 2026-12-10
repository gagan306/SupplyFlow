namespace SupplyFlow.BuildingBlocks.Application.Events;

public interface IModuleEvent
{
    DateTime OccurredAtUtc { get; }
}

public interface IModuleEventHandler<in TEvent> where TEvent : IModuleEvent
{
    Task HandleAsync(TEvent moduleEvent, CancellationToken cancellationToken = default);
}

public interface IModuleEventBus
{
    Task PublishAsync<TEvent>(TEvent moduleEvent, CancellationToken cancellationToken = default)
        where TEvent : IModuleEvent;
}
