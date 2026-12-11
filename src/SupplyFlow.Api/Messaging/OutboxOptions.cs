namespace SupplyFlow.Api.Messaging;

public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    public bool DispatcherEnabled { get; set; } = true;
    public int PollSeconds { get; set; } = 5;
    public int BatchSize { get; set; } = 50;
}
