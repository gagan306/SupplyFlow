using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Loans.Domain;
using SupplyFlow.Modules.Loans.Infrastructure;

namespace SupplyFlow.Modules.Loans;

public sealed class LoanOverviewReader(LoanDbContext db) : ILoanOverviewReader
{
    public async Task<LoanOverviewDto> GetOverviewAsync(long? organizationId, long? userId, CancellationToken ct)
    {
        var openStatuses = new[] { LoanStatus.Open, LoanStatus.Overdue };
        var loans = await db.Loans.AsNoTracking()
            .Where(l => openStatuses.Contains(l.Status))
            .Select(l => new { l.Status, l.DueAt, l.BorrowerUserId })
            .ToListAsync(ct);

        var now = DateTime.UtcNow;
        var openCount = loans.Count;
        var overdueCount = loans.Count(l => l.Status == LoanStatus.Overdue || l.DueAt < now);
        var myOpen = userId.HasValue ? loans.Count(l => l.BorrowerUserId == userId.Value) : 0;
        var activeReservations = await db.Reservations.AsNoTracking()
            .CountAsync(r => r.Status == ReservationStatus.Pending || r.Status == ReservationStatus.Confirmed, ct);

        return new LoanOverviewDto(openCount, overdueCount, myOpen, activeReservations);
    }
}

public static class LoansModuleExtensions
{
    public static IServiceCollection AddLoansModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<LoanDbContext>(configuration, LoanDbContext.Schema);
        services.AddScoped<ILoanOverviewReader, LoanOverviewReader>();
        return services;
    }
}
