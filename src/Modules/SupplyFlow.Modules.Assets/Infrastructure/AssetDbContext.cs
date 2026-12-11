using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SupplyFlow.BuildingBlocks.Application.Auditing;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Assets.Domain;

namespace SupplyFlow.Modules.Assets.Infrastructure;

public sealed class AssetDbContext(
    DbContextOptions<AssetDbContext> options,
    ITenantContext? tenantContext = null,
    IAuditCollector? auditCollector = null)
    : ModuleDbContextBase<AssetDbContext>(options, tenantContext, auditCollector)
{
    public const string Schema = "asset";
    protected override string SchemaName => Schema;

    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<MaintenanceLog> MaintenanceLogs => Set<MaintenanceLog>();
    public DbSet<AssetStatusHistory> AssetStatusHistory => Set<AssetStatusHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Asset>(entity =>
        {
            entity.ToTable("Assets");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.AssetTag).HasMaxLength(64).IsRequired();
            entity.Property(x => x.SerialNumber).HasMaxLength(128);
            if (Database.IsSqlite())
            {
                // SQLite has no rowversion column: keep a plain concurrency token for local runs.
                entity.Property(x => x.RowVersion).IsConcurrencyToken().ValueGeneratedNever();
            }
            else
            {
                entity.Property(x => x.RowVersion).IsRowVersion();
            }
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.AssetTag }).IsUnique();
            entity.HasIndex(x => new { x.OrganizationId, x.LocationId, x.Status });
        });

        modelBuilder.Entity<MaintenanceLog>(entity =>
        {
            entity.ToTable("MaintenanceLogs");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.MaintenanceType).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(1000);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.AssetId });

            entity.HasOne<Asset>()
                .WithMany()
                .HasForeignKey(x => x.AssetId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AssetStatusHistory>(entity =>
        {
            entity.ToTable("AssetStatusHistory");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.AssetId, x.ChangedAt });

            entity.HasOne<Asset>()
                .WithMany()
                .HasForeignKey(x => x.AssetId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public sealed class AssetDbContextFactory : IDesignTimeDbContextFactory<AssetDbContext>
{
    public AssetDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("SUPPLYFLOW_DESIGNTIME_CS")
            ?? "Server=localhost,1433;Database=SupplyFlowDb;User Id=sa;Password=SupplyFlow_LocalDev!2026;TrustServerCertificate=True;Encrypt=False;";
        var optionsBuilder = new DbContextOptionsBuilder<AssetDbContext>();
        optionsBuilder.UseSqlServer(cs, sql =>
        {
            sql.MigrationsHistoryTable($"__EFMigrationsHistory_{AssetDbContext.Schema}", AssetDbContext.Schema);
        });
        return new AssetDbContext(optionsBuilder.Options);
    }
}
