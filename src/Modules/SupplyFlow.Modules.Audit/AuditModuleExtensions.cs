using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Audit.Domain;
using SupplyFlow.Modules.Audit.Infrastructure;

namespace SupplyFlow.Modules.Audit;

public interface IAuditWriter
{
    Task WriteAsync(
        long? organizationId,
        long? userId,
        string actorEmail,
        string action,
        string entityType,
        string entityId,
        string? newValues = null,
        string? oldValues = null,
        string? ipAddress = null,
        CancellationToken ct = default);
}

public sealed class AuditWriter(AuditDbContext db) : IAuditWriter
{
    public async Task WriteAsync(
        long? organizationId,
        long? userId,
        string actorEmail,
        string action,
        string entityType,
        string entityId,
        string? newValues = null,
        string? oldValues = null,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        db.AuditLogs.Add(new AuditLog
        {
            OrganizationId = organizationId,
            UserId = userId,
            CreatedBy = string.IsNullOrWhiteSpace(actorEmail) ? "system" : actorEmail,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OldValues = oldValues,
            NewValues = newValues,
            IpAddress = ipAddress,
            CreatedAt = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);
    }
}

public sealed class AuditOverviewReader(AuditDbContext db) : IAuditOverviewReader
{
    public async Task<AuditOverviewDto> GetOverviewAsync(long? organizationId, CancellationToken ct)
    {
        var since = DateTime.UtcNow.AddHours(-24);
        var logsQuery = db.AuditLogs.AsNoTracking().Where(l => l.CreatedAt >= since);
        if (organizationId.HasValue)
        {
            logsQuery = logsQuery.Where(l => l.OrganizationId == organizationId.Value);
        }

        var count24h = await logsQuery.CountAsync(ct);
        var pendingOutbox = await db.OutboxMessages.AsNoTracking()
            .CountAsync(o => o.ProcessedAt == null, ct);

        return new AuditOverviewDto(count24h, pendingOutbox);
    }
}

public static class AuditModuleExtensions
{
    public static IServiceCollection AddAuditModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<AuditDbContext>(configuration, AuditDbContext.Schema);
        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddScoped<IAuditOverviewReader, AuditOverviewReader>();
        return services;
    }
}
