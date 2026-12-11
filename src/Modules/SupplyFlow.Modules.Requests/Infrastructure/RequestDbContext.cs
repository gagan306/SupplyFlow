using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SupplyFlow.BuildingBlocks.Application.Auditing;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Requests.Domain;

namespace SupplyFlow.Modules.Requests.Infrastructure;

public sealed class RequestDbContext(
    DbContextOptions<RequestDbContext> options,
    ITenantContext? tenantContext = null,
    IAuditCollector? auditCollector = null)
    : ModuleDbContextBase<RequestDbContext>(options, tenantContext, auditCollector)
{
    public const string Schema = "request";
    protected override string SchemaName => Schema;

    public DbSet<SupplyRequest> SupplyRequests => Set<SupplyRequest>();
    public DbSet<SupplyRequestLine> SupplyRequestLines => Set<SupplyRequestLine>();
    public DbSet<RequestApproval> RequestApprovals => Set<RequestApproval>();
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<ShipmentLine> ShipmentLines => Set<ShipmentLine>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<SupplyRequest>(entity =>
        {
            entity.ToTable("SupplyRequests");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.RequestNumber).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.RequestNumber }).IsUnique();
            entity.HasIndex(x => new { x.OrganizationId, x.Status, x.SupplyingUnitId });

            entity.HasOne<SupplyRequest>()
                .WithMany()
                .HasForeignKey(x => x.ParentRequestId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SupplyRequestLine>(entity =>
        {
            entity.ToTable("SupplyRequestLines");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Note).HasMaxLength(320);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.RequestId });

            entity.HasOne<SupplyRequest>()
                .WithMany()
                .HasForeignKey(x => x.RequestId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RequestApproval>(entity =>
        {
            entity.ToTable("RequestApprovals");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Comment).HasMaxLength(500);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.RequestId });

            entity.HasOne<SupplyRequest>()
                .WithMany()
                .HasForeignKey(x => x.RequestId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Shipment>(entity =>
        {
            entity.ToTable("Shipments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.RequestId, x.Status });

            entity.HasOne<SupplyRequest>()
                .WithMany()
                .HasForeignKey(x => x.RequestId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ShipmentLine>(entity =>
        {
            entity.ToTable("ShipmentLines");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.ShipmentId });

            entity.HasOne<Shipment>()
                .WithMany()
                .HasForeignKey(x => x.ShipmentId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public sealed class RequestDbContextFactory : IDesignTimeDbContextFactory<RequestDbContext>
{
    public RequestDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("SUPPLYFLOW_DESIGNTIME_CS")
            ?? "Server=localhost,1433;Database=SupplyFlowDb;User Id=sa;Password=SupplyFlow_LocalDev!2026;TrustServerCertificate=True;Encrypt=False;";
        var optionsBuilder = new DbContextOptionsBuilder<RequestDbContext>();
        optionsBuilder.UseSqlServer(cs, sql =>
        {
            sql.MigrationsHistoryTable($"__EFMigrationsHistory_{RequestDbContext.Schema}", RequestDbContext.Schema);
        });
        return new RequestDbContext(optionsBuilder.Options);
    }
}
