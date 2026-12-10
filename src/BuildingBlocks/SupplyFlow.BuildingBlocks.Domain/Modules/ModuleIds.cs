namespace SupplyFlow.BuildingBlocks.Domain.Modules;

public static class ModuleIds
{
    public const string Identity = "Identity";
    public const string Organization = "Organization";
    public const string Catalog = "Catalog";
    public const string Barcode = "Barcode";
    public const string Stock = "Stock";
    public const string Assets = "Assets";
    public const string Loans = "Loans";
    public const string Requests = "Requests";
    public const string Notifications = "Notifications";
    public const string Audit = "Audit";

    public static readonly IReadOnlyList<string> All =
    [
        Identity, Organization, Catalog, Barcode, Stock,
        Assets, Loans, Requests, Notifications, Audit
    ];
}
