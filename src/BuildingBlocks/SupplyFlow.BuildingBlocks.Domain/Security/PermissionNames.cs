namespace SupplyFlow.BuildingBlocks.Domain.Security;

public static class PermissionNames
{
    public const string PlatformAdmin = "Platform.Admin";
    public const string OrgRead = "Org.Read";
    public const string OrgManage = "Org.Manage";
    public const string UsersManage = "Users.Manage";
    public const string CatalogRead = "Catalog.Read";
    public const string CatalogManage = "Catalog.Manage";
    public const string BarcodeRead = "Barcode.Read";
    public const string BarcodeGenerate = "Barcode.Generate";
    public const string StockRead = "Stock.Read";
    public const string StockWrite = "Stock.Write";
    public const string AssetsRead = "Assets.Read";
    public const string AssetsWrite = "Assets.Write";
    public const string LoansReadSelf = "Loans.ReadSelf";
    public const string LoansReadUnit = "Loans.ReadUnit";
    public const string LoansCheckout = "Loans.Checkout";
    public const string RequestsRead = "Requests.Read";
    public const string RequestsCreate = "Requests.Create";
    public const string RequestsApprove = "Requests.Approve";
    public const string RequestsDispatch = "Requests.Dispatch";
    public const string NotificationsRead = "Notifications.Read";
    public const string NotificationsChat = "Notifications.Chat";
    public const string AuditRead = "Audit.Read";

    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> RolePermissions =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            [RoleNames.PlatformAdmin] =
            [
                PlatformAdmin, OrgRead, OrgManage, UsersManage, AuditRead, NotificationsRead
            ],
            [RoleNames.OrganizationAdmin] =
            [
                OrgRead, OrgManage, UsersManage, CatalogRead, CatalogManage,
                BarcodeRead, BarcodeGenerate, StockRead, AssetsRead, AssetsWrite,
                LoansReadSelf, LoansReadUnit, RequestsRead, RequestsCreate, RequestsApprove,
                NotificationsRead, NotificationsChat, AuditRead
            ],
            [RoleNames.UnitManager] =
            [
                OrgRead, CatalogRead, BarcodeRead, StockRead, AssetsRead,
                LoansReadSelf, LoansReadUnit, RequestsRead, RequestsCreate, RequestsApprove,
                NotificationsRead, NotificationsChat, AuditRead
            ],
            [RoleNames.StoreKeeper] =
            [
                OrgRead, CatalogRead, BarcodeRead, BarcodeGenerate, StockRead, StockWrite,
                AssetsRead, AssetsWrite, LoansReadSelf, LoansReadUnit, LoansCheckout,
                RequestsRead, RequestsCreate, RequestsDispatch, NotificationsRead, NotificationsChat
            ],
            [RoleNames.Staff] =
            [
                OrgRead, CatalogRead, BarcodeRead, LoansReadSelf,
                RequestsRead, RequestsCreate, NotificationsRead, NotificationsChat
            ]
        };

    public static IReadOnlyList<string> GetPermissionsForRoles(IEnumerable<string> roles)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var role in roles)
        {
            if (RolePermissions.TryGetValue(role, out var perms))
            {
                foreach (var perm in perms)
                {
                    set.Add(perm);
                }
            }
        }
        return set.OrderBy(x => x, StringComparer.Ordinal).ToArray();
    }
}
