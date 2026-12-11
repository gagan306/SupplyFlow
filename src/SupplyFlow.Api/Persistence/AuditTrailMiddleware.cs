using SupplyFlow.BuildingBlocks.Application.Auditing;
using SupplyFlow.Modules.Audit.Domain;
using SupplyFlow.Modules.Audit.Infrastructure;

namespace SupplyFlow.Api.Persistence;

// Persists the row-level audit entries captured by every module DbContext during the
// request. Auditing is best-effort: it must never break the business response.
public sealed class AuditTrailMiddleware(RequestDelegate next, ILogger<AuditTrailMiddleware> logger)
{
    public async Task InvokeAsync(
        HttpContext context,
        IAuditCollector collector,
        AuditDbContext auditDb)
    {
        try
        {
            await next(context);
        }
        finally
        {
            var entries = collector.Drain();
            if (entries.Count > 0)
            {
                var ipAddress = context.Connection.RemoteIpAddress?.ToString();
                foreach (var entry in entries)
                {
                    auditDb.AuditLogs.Add(new AuditLog
                    {
                        OrganizationId = entry.OrganizationId,
                        UserId = entry.UserId,
                        CreatedBy = entry.ActorEmail,
                        Action = entry.Action,
                        EntityType = entry.EntityType,
                        EntityId = entry.EntityId,
                        OldValues = entry.OldValues,
                        NewValues = entry.NewValues,
                        IpAddress = entry.IpAddress ?? ipAddress,
                        CreatedAt = entry.CreatedAtUtc
                    });
                }

                try
                {
                    await auditDb.SaveChangesAsync(CancellationToken.None);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Could not persist {Count} audit entries.", entries.Count);
                }
            }
        }
    }
}
