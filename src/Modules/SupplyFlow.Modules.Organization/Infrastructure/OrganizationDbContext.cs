using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SupplyFlow.BuildingBlocks.Application.Auditing;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Organization.Domain;

namespace SupplyFlow.Modules.Organization.Infrastructure;

public sealed class OrganizationDbContext(
    DbContextOptions<OrganizationDbContext> options,
    ITenantContext? tenantContext = null,
    IAuditCollector? auditCollector = null)
    : ModuleDbContextBase<OrganizationDbContext>(options, tenantContext, auditCollector)
{
    public const string Schema = "org";
    protected override string SchemaName => Schema;

    public DbSet<OrganizationEntity> Organizations => Set<OrganizationEntity>();
    public DbSet<OrgUnit> OrgUnits => Set<OrgUnit>();
    public DbSet<Location> Locations => Set<Location>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<OrganizationEntity>(entity =>
        {
            entity.ToTable("Organizations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Slug).HasMaxLength(100).IsRequired();
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => x.Slug).IsUnique();
        });

        modelBuilder.Entity<OrgUnit>(entity =>
        {
            entity.ToTable("OrgUnits");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Code).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Path).HasMaxLength(512).IsRequired();
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.Code }).IsUnique();
            entity.HasIndex(x => new { x.OrganizationId, x.Path });

            entity.HasOne<OrganizationEntity>()
                .WithMany()
                .HasForeignKey(x => x.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<OrgUnit>()
                .WithMany()
                .HasForeignKey(x => x.ParentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Location>(entity =>
        {
            entity.ToTable("Locations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Address).HasMaxLength(320);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.OrgUnitId });

            entity.HasOne<OrgUnit>()
                .WithMany()
                .HasForeignKey(x => x.OrgUnitId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public sealed class OrganizationDbContextFactory : IDesignTimeDbContextFactory<OrganizationDbContext>
{
    public OrganizationDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("SUPPLYFLOW_DESIGNTIME_CS")
            ?? "Server=localhost,1433;Database=SupplyFlowDb;User Id=sa;Password=SupplyFlow_LocalDev!2026;TrustServerCertificate=True;Encrypt=False;";
        var optionsBuilder = new DbContextOptionsBuilder<OrganizationDbContext>();
        optionsBuilder.UseSqlServer(cs, sql =>
        {
            sql.MigrationsHistoryTable($"__EFMigrationsHistory_{OrganizationDbContext.Schema}", OrganizationDbContext.Schema);
        });
        return new OrganizationDbContext(optionsBuilder.Options);
    }
}
