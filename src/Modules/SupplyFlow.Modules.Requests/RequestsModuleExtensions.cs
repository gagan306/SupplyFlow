using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Requests.Domain;
using SupplyFlow.Modules.Requests.Infrastructure;

namespace SupplyFlow.Modules.Requests;

public sealed class RequestOverviewReader(RequestDbContext db) : IRequestOverviewReader
{
    public async Task<RequestOverviewDto> GetOverviewAsync(
        long? organizationId,
        IReadOnlyList<long> scopedUnitIds,
        CancellationToken ct)
    {
        var query = db.SupplyRequests.AsNoTracking().AsQueryable();
        if (scopedUnitIds.Count > 0)
        {
            query = query.Where(r =>
                scopedUnitIds.Contains(r.RequestingUnitId) ||
                scopedUnitIds.Contains(r.SupplyingUnitId));
        }

        var statuses = await query.Select(r => r.Status).ToListAsync(ct);
        var pendingApproval = statuses.Count(s => s == SupplyRequestStatus.Submitted);
        var draftOrSubmitted = statuses.Count(s => s == SupplyRequestStatus.Draft || s == SupplyRequestStatus.Submitted);
        var escalated = statuses.Count(s => s == SupplyRequestStatus.Escalated);

        var inTransit = await db.Shipments.AsNoTracking()
            .CountAsync(s => s.Status == ShipmentStatus.Dispatched, ct);

        return new RequestOverviewDto(pendingApproval, draftOrSubmitted, inTransit, escalated);
    }
}

public static class RequestsModuleExtensions
{
    public static IServiceCollection AddRequestsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<RequestDbContext>(configuration, RequestDbContext.Schema);
        services.AddScoped<IRequestOverviewReader, RequestOverviewReader>();
        return services;
    }
}
