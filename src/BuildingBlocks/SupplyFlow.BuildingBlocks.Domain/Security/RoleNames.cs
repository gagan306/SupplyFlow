namespace SupplyFlow.BuildingBlocks.Domain.Security;

public static class RoleNames
{
    public const string PlatformAdmin = "PlatformAdmin";
    public const string OrganizationAdmin = "OrganizationAdmin";
    public const string UnitManager = "UnitManager";
    public const string StoreKeeper = "StoreKeeper";
    public const string Staff = "Staff";

    public static readonly IReadOnlyList<string> All =
    [
        PlatformAdmin,
        OrganizationAdmin,
        UnitManager,
        StoreKeeper,
        Staff
    ];
}
