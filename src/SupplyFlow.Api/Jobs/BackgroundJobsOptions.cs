namespace SupplyFlow.Api.Jobs;

public sealed class BackgroundJobsOptions
{
    public const string SectionName = "BackgroundJobs";

    public bool Enabled { get; set; } = true;

    // "Memory" (default, zero setup) or "SqlServer" (durable, configured in docker-compose).
    public string Storage { get; set; } = "Memory";

    public string OverdueLoansCron { get; set; } = "0 2 * * *";

    public string LowStockCron { get; set; } = "30 2 * * *";
}
