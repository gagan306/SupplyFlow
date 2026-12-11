using Hangfire;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Events;
using SupplyFlow.BuildingBlocks.Application.Identity;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Assets.Infrastructure;
using SupplyFlow.Modules.Catalog.Infrastructure;
using SupplyFlow.Modules.Loans.Domain;
using SupplyFlow.Modules.Loans.Infrastructure;
using SupplyFlow.Modules.Organization.Infrastructure;
using SupplyFlow.Modules.Stock.Infrastructure;

namespace SupplyFlow.Api.Jobs;

// Recurring maintenance jobs. They run outside an HTTP request, so they explicitly set
// a system tenant scope per organization before raising events that write notifications.
public sealed class MaintenanceJobs(
    IServiceScopeFactory scopeFactory,
    ILogger<MaintenanceJobs> logger)
{
    [DisableConcurrentExecution(timeoutInSeconds: 300)]
    public async Task MarkOverdueLoansAsync()
    {
        using var scope = scopeFactory.CreateScope();
        var sp = scope.ServiceProvider;
        var tenantContext = sp.GetRequiredService<MutableTenantContext>();
        var loanDb = sp.GetRequiredService<LoanDbContext>();
        var assetDb = sp.GetRequiredService<AssetDbContext>();
        var eventBus = sp.GetRequiredService<IModuleEventBus>();

        var now = DateTime.UtcNow;
        var loans = await loanDb.Loans.IgnoreQueryFilters()
            .Where(l => !l.IsDeleted && l.Status == LoanStatus.Open && l.DueAt < now)
            .ToListAsync();

        if (loans.Count == 0)
        {
            logger.LogInformation("Overdue loan check: nothing overdue.");
            return;
        }

        var assetIds = loans.Select(l => l.AssetId).Distinct().ToList();
        var assetTags = (await assetDb.Assets.IgnoreQueryFilters()
                .Where(a => assetIds.Contains(a.Id))
                .Select(a => new { a.Id, a.AssetTag })
                .ToListAsync())
            .ToDictionary(a => a.Id, a => a.AssetTag);

        foreach (var loan in loans)
        {
            loan.Status = LoanStatus.Overdue;
        }
        await loanDb.SaveChangesAsync();

        foreach (var group in loans.GroupBy(l => l.OrganizationId))
        {
            tenantContext.SetSystemMigrationScope(group.Key);
            foreach (var loan in group)
            {
                await eventBus.PublishAsync(new LoanOverdueEvent(
                    loan.OrganizationId, loan.Id, loan.AssetId, loan.BorrowerUserId,
                    assetTags.GetValueOrDefault(loan.AssetId, $"Asset #{loan.AssetId}"),
                    loan.DueAt, now));
            }
        }

        logger.LogInformation("Overdue loan check: marked {Count} loan(s) overdue.", loans.Count);
    }

    [DisableConcurrentExecution(timeoutInSeconds: 300)]
    public async Task CheckLowStockAsync()
    {
        using var scope = scopeFactory.CreateScope();
        var sp = scope.ServiceProvider;
        var tenantContext = sp.GetRequiredService<MutableTenantContext>();
        var stockDb = sp.GetRequiredService<StockDbContext>();
        var catalogDb = sp.GetRequiredService<CatalogDbContext>();
        var orgDb = sp.GetRequiredService<OrganizationDbContext>();
        var userDirectory = sp.GetRequiredService<IUserDirectory>();
        var eventBus = sp.GetRequiredService<IModuleEventBus>();

        var balances = await stockDb.StockBalances.IgnoreQueryFilters()
            .Where(b => !b.IsDeleted)
            .ToListAsync();
        var items = (await catalogDb.Items.IgnoreQueryFilters()
                .Where(i => !i.IsDeleted && i.ReorderLevel > 0)
                .Select(i => new { i.Id, i.Name, i.ReorderLevel })
                .ToListAsync())
            .ToDictionary(i => i.Id, i => i);
        var locations = (await orgDb.Locations.IgnoreQueryFilters()
                .Where(l => !l.IsDeleted)
                .Select(l => new { l.Id, l.Name, l.OrgUnitId })
                .ToListAsync())
            .ToDictionary(l => l.Id, l => l);

        var raised = 0;
        foreach (var organization in balances.GroupBy(b => b.OrganizationId))
        {
            tenantContext.SetSystemMigrationScope(organization.Key);

            foreach (var balance in organization)
            {
                if (!items.TryGetValue(balance.ItemId, out var item)) continue;
                var available = balance.Quantity - balance.ReservedQty;
                if (available > item.ReorderLevel) continue;
                if (!locations.TryGetValue(balance.LocationId, out var location)) continue;

                var recipients = await userDirectory.GetActiveUserIdsInUnitAsync(organization.Key, location.OrgUnitId);
                if (recipients.Count == 0) continue;

                await eventBus.PublishAsync(new LowStockDetectedEvent(
                    organization.Key, balance.ItemId, item.Name,
                    balance.LocationId, location.Name,
                    available, item.ReorderLevel, recipients, DateTime.UtcNow));
                raised++;
            }
        }

        logger.LogInformation("Low stock check: raised {Count} alert(s).", raised);
    }
}
