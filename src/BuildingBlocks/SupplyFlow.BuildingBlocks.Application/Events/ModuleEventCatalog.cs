namespace SupplyFlow.BuildingBlocks.Application.Events;

// Every integration event is declared in this assembly, so the outbox can map a stored
// type name back to a CLR type without referencing any module.
public static class ModuleEventCatalog
{
    public static IReadOnlyDictionary<string, Type> ByName { get; } = typeof(IModuleEvent).Assembly
        .GetTypes()
        .Where(t => typeof(IModuleEvent).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface)
        .ToDictionary(t => t.FullName ?? t.Name, t => t, StringComparer.Ordinal);

    public static Type? Resolve(string eventType) => ByName.GetValueOrDefault(eventType);
}
