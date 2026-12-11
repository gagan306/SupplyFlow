namespace SupplyFlow.BuildingBlocks.Application.Identity;

// Read-only directory contract. Modules (notifications, background jobs) can resolve
// recipients without reading the Identity schema themselves.

public interface IUserDirectory
{
    Task<IReadOnlyList<long>> GetActiveUserIdsInUnitAsync(
        long organizationId,
        long orgUnitId,
        CancellationToken ct = default);
}
