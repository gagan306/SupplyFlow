using SupplyFlow.BuildingBlocks.Application.Auditing;

namespace SupplyFlow.Api.Persistence;

public sealed class AuditCollector : IAuditCollector
{
    private readonly List<AuditEntry> _entries = [];

    public void Add(AuditEntry entry) => _entries.Add(entry);

    public IReadOnlyList<AuditEntry> Drain()
    {
        var drained = _entries.ToList();
        _entries.Clear();
        return drained;
    }
}
