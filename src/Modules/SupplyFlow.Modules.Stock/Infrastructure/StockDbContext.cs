using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SupplyFlow.BuildingBlocks.Application.Auditing;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Stock.Domain;

namespace SupplyFlow.Modules.Stock.Infrastructure;

public sealed class StockDbContext(
    DbContextOptions<StockDbContext> options,
    ITenantContext? tenantContext = null,
    IAuditCollector? auditCollector = null)
    : ModuleDbContextBase<StockDbContext>(options, tenantContext, auditCollector)
{
    public const string Schema = "stock";
    protected override string SchemaName => Schema;

    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<StockBalance>(entity =>
        {
            entity.ToTable("StockBalances");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            if (Database.IsSqlite())
            {
                // SQLite has no rowversion column: keep a plain concurrency token for local runs.
                entity.Property(x => x.RowVersion).IsConcurrencyToken().ValueGeneratedNever();
            }
            else
            {
                entity.Property(x => x.RowVersion).IsRowVersion();
            }
            entity.HasIndex(x => new { x.OrganizationId, x.ItemId, x.LocationId }).IsUnique();
            entity.Ignore(x => x.AvailableQty);
        });

        modelBuilder.Entity<StockMovement>(entity =>
        {
            entity.ToTable("StockMovements");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ReferenceType).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Note).HasMaxLength(500);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.ItemId, x.LocationId, x.CreatedAt });
        });

        modelBuilder.Entity<GoodsReceipt>(entity =>
        {
            entity.ToTable("GoodsReceipts");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ReceiptNumber).HasMaxLength(64).IsRequired();
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.ReceiptNumber }).IsUnique();
        });

        modelBuilder.Entity<GoodsReceiptLine>(entity =>
        {
            entity.ToTable("GoodsReceiptLines");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.ReceiptId });

            entity.HasOne<GoodsReceipt>()
                .WithMany()
                .HasForeignKey(x => x.ReceiptId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public sealed class StockDbContextFactory : IDesignTimeDbContextFactory<StockDbContext>
{
    public StockDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("SUPPLYFLOW_DESIGNTIME_CS")
            ?? "Server=localhost,1433;Database=SupplyFlowDb;User Id=sa;Password=SupplyFlow_LocalDev!2026;TrustServerCertificate=True;Encrypt=False;";
        var optionsBuilder = new DbContextOptionsBuilder<StockDbContext>();
        optionsBuilder.UseSqlServer(cs, sql =>
        {
            sql.MigrationsHistoryTable($"__EFMigrationsHistory_{StockDbContext.Schema}", StockDbContext.Schema);
        });
        return new StockDbContext(optionsBuilder.Options);
    }
}
