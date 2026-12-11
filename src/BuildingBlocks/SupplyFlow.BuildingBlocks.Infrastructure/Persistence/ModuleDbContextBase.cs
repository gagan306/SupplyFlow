using System.Linq.Expressions;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SupplyFlow.BuildingBlocks.Application.Auditing;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Entities;

namespace SupplyFlow.BuildingBlocks.Infrastructure.Persistence;

public abstract class ModuleDbContextBase<TContext>(
    DbContextOptions<TContext> options,
    ITenantContext? tenantContext = null,
    IAuditCollector? auditCollector = null) : DbContext(options)
    where TContext : DbContext
{
    private static readonly HashSet<string> ExcludedAuditEntities = new(StringComparer.Ordinal)
    {
        "AuditLog", "OutboxMessage", "RefreshToken"
    };

    private static readonly HashSet<string> SensitiveAuditProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "PasswordHash", "SecurityStamp", "ConcurrencyStamp", "TokenHash", "RowVersion",
        "NormalizedEmail", "NormalizedUserName"
    };

    protected abstract string SchemaName { get; }

    public long? CurrentOrganizationId => tenantContext?.OrganizationId;
    public bool BypassTenantFilter => tenantContext?.IsPlatformAdmin == true && tenantContext.OrganizationId is null;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(SchemaName);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var clrType = entityType.ClrType;
            if (typeof(AuditableEntity).IsAssignableFrom(clrType) || typeof(ITenantEntity).IsAssignableFrom(clrType))
            {
                var parameter = Expression.Parameter(clrType, "e");
                Expression? filter = null;

                if (typeof(AuditableEntity).IsAssignableFrom(clrType))
                {
                    var isDeletedProp = Expression.Property(parameter, nameof(AuditableEntity.IsDeleted));
                    filter = Expression.Equal(isDeletedProp, Expression.Constant(false));
                }

                if (typeof(ITenantEntity).IsAssignableFrom(clrType))
                {
                    var orgIdProp = Expression.Property(parameter, nameof(ITenantEntity.OrganizationId));
                    var currentOrgExpr = Expression.Property(Expression.Constant(this), nameof(CurrentOrganizationId));
                    var bypassExpr = Expression.Property(Expression.Constant(this), nameof(BypassTenantFilter));

                    var hasOrgMatch = Expression.AndAlso(
                        Expression.NotEqual(currentOrgExpr, Expression.Constant(null, typeof(long?))),
                        Expression.Equal(
                            Expression.Convert(orgIdProp, typeof(long?)),
                            currentOrgExpr));

                    var tenantFilter = Expression.OrElse(bypassExpr, hasOrgMatch);
                    filter = filter is null ? tenantFilter : Expression.AndAlso(filter, tenantFilter);
                }

                if (filter is not null)
                {
                    modelBuilder.Entity(clrType).HasQueryFilter(Expression.Lambda(filter, parameter));
                }
            }
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(64);
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var actor = string.IsNullOrWhiteSpace(tenantContext?.UserEmail) ? "system" : tenantContext!.UserEmail;

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedAt == default)
                {
                    entry.Entity.CreatedAt = now;
                }
                if (string.IsNullOrWhiteSpace(entry.Entity.CreatedBy))
                {
                    entry.Entity.CreatedBy = actor;
                }
            }
            else if (entry.State == EntityState.Modified && entry.Entity is AuditableEntity auditable)
            {
                auditable.UpdatedAt = now;
            }
        }

        // Snapshot before saving: EF Core resets entry states to Unchanged after SaveChanges.
        var auditSnapshot = CaptureAuditSnapshot();

        var affected = await base.SaveChangesAsync(cancellationToken);
        PersistAuditSnapshot(auditSnapshot);
        return affected;
    }

    private sealed record PendingAudit(AuditEntry Entry, EntityEntry Tracked, string? PrimaryKeyName, bool IsAdded);

    private List<PendingAudit> CaptureAuditSnapshot()
    {
        var snapshot = new List<PendingAudit>();
        if (auditCollector is null)
        {
            return snapshot;
        }

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var entityType = entry.Metadata.ClrType.Name;
            if (ExcludedAuditEntities.Contains(entityType))
            {
                continue;
            }

            var primaryKey = entry.Properties.FirstOrDefault(p => p.Metadata.IsPrimaryKey());
            var entityId = (primaryKey?.CurrentValue ?? primaryKey?.OriginalValue)?.ToString() ?? "0";

            long? organizationId = null;
            var orgProperty = entry.Properties.FirstOrDefault(p => p.Metadata.Name == nameof(ITenantEntity.OrganizationId));
            if (orgProperty?.CurrentValue is long orgId)
            {
                organizationId = orgId;
            }

            var oldValues = entry.State == EntityState.Added
                ? null
                : Serialize(
                    entry.State == EntityState.Modified
                        ? entry.Properties.Where(p => p.IsModified)
                        : entry.Properties,
                    original: true);

            var newValues = entry.State == EntityState.Deleted
                ? null
                : Serialize(
                    entry.State == EntityState.Modified
                        ? entry.Properties.Where(p => p.IsModified)
                        : entry.Properties,
                    original: false);

            var auditEntry = new AuditEntry(
                organizationId,
                tenantContext?.UserId,
                string.IsNullOrWhiteSpace(tenantContext?.UserEmail) ? "system" : tenantContext!.UserEmail,
                $"{entityType}.{entry.State}",
                entityType,
                entityId,
                oldValues,
                newValues,
                null,
                DateTime.UtcNow);

            snapshot.Add(new PendingAudit(
                auditEntry,
                entry,
                primaryKey?.Metadata.Name,
                entry.State == EntityState.Added));
        }

        return snapshot;
    }

    private void PersistAuditSnapshot(List<PendingAudit> snapshot)
    {
        if (auditCollector is null)
        {
            return;
        }

        foreach (var pending in snapshot)
        {
            // Ids of added rows are generated by the database during the save, so the
            // stored values are refreshed from the tracked entity afterwards.
            var entry = pending.IsAdded
                ? pending.Entry with
                {
                    EntityId = pending.PrimaryKeyName is not null
                        ? pending.Tracked.Property(pending.PrimaryKeyName).CurrentValue?.ToString() ?? pending.Entry.EntityId
                        : pending.Entry.EntityId,
                    NewValues = Serialize(pending.Tracked.Properties, original: false) ?? pending.Entry.NewValues
                }
                : pending.Entry;
            auditCollector.Add(entry);
        }
    }

    private static string? Serialize(IEnumerable<PropertyEntry> properties, bool original)
    {
        var values = new Dictionary<string, object?>();
        foreach (var property in properties)
        {
            if (SensitiveAuditProperties.Contains(property.Metadata.Name))
            {
                continue;
            }

            var value = original ? property.OriginalValue : property.CurrentValue;
            if (value is byte[])
            {
                continue;
            }
            values[property.Metadata.Name] = value is Enum enumValue ? enumValue.ToString() : value;
            if (values.Count >= 30)
            {
                break;
            }
        }

        if (values.Count == 0)
        {
            return null;
        }

        var json = JsonSerializer.Serialize(values);
        return json.Length > 4000 ? json[..4000] : json;
    }
}
