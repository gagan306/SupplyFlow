using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Domain.Entities;

namespace SupplyFlow.BuildingBlocks.Infrastructure.Persistence;

public abstract class ModuleDbContextBase<TContext>(
    DbContextOptions<TContext> options,
    ITenantContext? tenantContext = null) : DbContext(options)
    where TContext : DbContext
{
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

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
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

        return base.SaveChangesAsync(cancellationToken);
    }
}
