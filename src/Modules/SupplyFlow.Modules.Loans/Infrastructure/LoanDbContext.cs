using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SupplyFlow.BuildingBlocks.Application.Auditing;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Loans.Domain;

namespace SupplyFlow.Modules.Loans.Infrastructure;

public sealed class LoanDbContext(
    DbContextOptions<LoanDbContext> options,
    ITenantContext? tenantContext = null,
    IAuditCollector? auditCollector = null)
    : ModuleDbContextBase<LoanDbContext>(options, tenantContext, auditCollector)
{
    public const string Schema = "loan";
    protected override string SchemaName => Schema;

    public DbSet<Loan> Loans => Set<Loan>();
    public DbSet<Reservation> Reservations => Set<Reservation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Loan>(entity =>
        {
            entity.ToTable("Loans");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ConditionOut).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ConditionIn).HasMaxLength(64);
            entity.Property(x => x.Note).HasMaxLength(500);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();

            // Plan invariant: An asset can never have two open loans at the same time.
            entity.HasIndex(x => new { x.OrganizationId, x.AssetId })
                .IsUnique()
                .HasFilter("[Status] IN ('Open', 'Overdue') AND [IsDeleted] = 0");

            entity.HasIndex(x => new { x.OrganizationId, x.BorrowerUserId, x.Status });
        });

        modelBuilder.Entity<Reservation>(entity =>
        {
            entity.ToTable("Reservations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.AssetId, x.Status });
        });
    }
}

public sealed class LoanDbContextFactory : IDesignTimeDbContextFactory<LoanDbContext>
{
    public LoanDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("SUPPLYFLOW_DESIGNTIME_CS")
            ?? "Server=localhost,1433;Database=SupplyFlowDb;User Id=sa;Password=SupplyFlow_LocalDev!2026;TrustServerCertificate=True;Encrypt=False;";
        var optionsBuilder = new DbContextOptionsBuilder<LoanDbContext>();
        optionsBuilder.UseSqlServer(cs, sql =>
        {
            sql.MigrationsHistoryTable($"__EFMigrationsHistory_{LoanDbContext.Schema}", LoanDbContext.Schema);
        });
        return new LoanDbContext(optionsBuilder.Options);
    }
}
