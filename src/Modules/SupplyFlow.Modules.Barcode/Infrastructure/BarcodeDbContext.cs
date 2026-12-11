using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SupplyFlow.BuildingBlocks.Application.Auditing;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Barcode.Domain;

namespace SupplyFlow.Modules.Barcode.Infrastructure;

public sealed class BarcodeDbContext(
    DbContextOptions<BarcodeDbContext> options,
    ITenantContext? tenantContext = null,
    IAuditCollector? auditCollector = null)
    : ModuleDbContextBase<BarcodeDbContext>(options, tenantContext, auditCollector)
{
    public const string Schema = "barcode";
    protected override string SchemaName => Schema;

    public DbSet<BarcodeRecord> Barcodes => Set<BarcodeRecord>();
    public DbSet<LabelBatch> LabelBatches => Set<LabelBatch>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<BarcodeRecord>(entity =>
        {
            entity.ToTable("Barcodes");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(128).IsRequired();
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasIndex(x => new { x.OrganizationId, x.TargetType, x.TargetId });
        });

        modelBuilder.Entity<LabelBatch>(entity =>
        {
            entity.ToTable("LabelBatches");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.FileUrl).HasMaxLength(500);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => x.OrganizationId);
        });
    }
}

public sealed class BarcodeDbContextFactory : IDesignTimeDbContextFactory<BarcodeDbContext>
{
    public BarcodeDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("SUPPLYFLOW_DESIGNTIME_CS")
            ?? "Server=localhost,1433;Database=SupplyFlowDb;User Id=sa;Password=SupplyFlow_LocalDev!2026;TrustServerCertificate=True;Encrypt=False;";
        var optionsBuilder = new DbContextOptionsBuilder<BarcodeDbContext>();
        optionsBuilder.UseSqlServer(cs, sql =>
        {
            sql.MigrationsHistoryTable($"__EFMigrationsHistory_{BarcodeDbContext.Schema}", BarcodeDbContext.Schema);
        });
        return new BarcodeDbContext(optionsBuilder.Options);
    }
}
