namespace SupplyFlow.BuildingBlocks.Application.Contracts;

public sealed record ModuleOptions
{
    public const string SectionName = "Modules";
    public Dictionary<string, ModuleToggle> Flags { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsEnabled(string moduleName) =>
        !Flags.TryGetValue(moduleName, out var toggle) || toggle.Enabled;
}

public sealed record ModuleToggle
{
    public bool Enabled { get; init; } = true;
}

public sealed record OrganizationOverviewDto(
    int TotalOrganizations,
    int TotalUnits,
    int TotalLocations,
    int StoreLocations);

public sealed record CatalogOverviewDto(
    int TotalItems,
    int ConsumableItems,
    int ReusableItems,
    int SuppliersCount,
    int CategoriesCount);

public sealed record BarcodeOverviewDto(
    int TotalCodes,
    int QrCodes,
    int Code128Codes,
    int LabelBatches);

public sealed record StockOverviewDto(
    decimal TotalOnHandQty,
    decimal TotalReservedQty,
    decimal TotalAvailableQty,
    int LowStockItemsCount,
    int RecentMovementsCount);

public sealed record AssetOverviewDto(
    int TotalAssets,
    int AvailableAssets,
    int CheckedOutAssets,
    int InTransitAssets,
    int MaintenanceAssets);

public sealed record LoanOverviewDto(
    int OpenLoansCount,
    int OverdueLoansCount,
    int MyOpenLoansCount,
    int ActiveReservationsCount);

public sealed record RequestOverviewDto(
    int PendingApprovalCount,
    int DraftOrSubmittedCount,
    int InTransitShipmentsCount,
    int EscalatedCount);

public sealed record NotificationOverviewDto(
    int UnreadCount,
    int ActiveConversationsCount);

public sealed record AuditOverviewDto(
    int TotalAuditEventsLast24h,
    int PendingOutboxMessages);

public interface IOrganizationOverviewReader
{
    Task<OrganizationOverviewDto> GetOverviewAsync(long? organizationId, string? unitPathPrefix, CancellationToken ct);
}

public interface ICatalogOverviewReader
{
    Task<CatalogOverviewDto> GetOverviewAsync(long? organizationId, CancellationToken ct);
}

public interface IBarcodeOverviewReader
{
    Task<BarcodeOverviewDto> GetOverviewAsync(long? organizationId, CancellationToken ct);
}

public interface IStockOverviewReader
{
    Task<StockOverviewDto> GetOverviewAsync(long? organizationId, IReadOnlyList<long> allowedLocationIds, CancellationToken ct);
}

public interface IAssetOverviewReader
{
    Task<AssetOverviewDto> GetOverviewAsync(long? organizationId, IReadOnlyList<long> allowedLocationIds, CancellationToken ct);
}

public interface ILoanOverviewReader
{
    Task<LoanOverviewDto> GetOverviewAsync(long? organizationId, long? userId, CancellationToken ct);
}

public interface IRequestOverviewReader
{
    Task<RequestOverviewDto> GetOverviewAsync(long? organizationId, IReadOnlyList<long> scopedUnitIds, CancellationToken ct);
}

public interface INotificationOverviewReader
{
    Task<NotificationOverviewDto> GetOverviewAsync(long? organizationId, long? userId, CancellationToken ct);
}

public interface IAuditOverviewReader
{
    Task<AuditOverviewDto> GetOverviewAsync(long? organizationId, CancellationToken ct);
}
