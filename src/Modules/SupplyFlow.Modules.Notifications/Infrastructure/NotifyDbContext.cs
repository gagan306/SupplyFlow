using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SupplyFlow.BuildingBlocks.Application.Auditing;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Infrastructure.Persistence;
using SupplyFlow.Modules.Notifications.Domain;

namespace SupplyFlow.Modules.Notifications.Infrastructure;

public sealed class NotifyDbContext(
    DbContextOptions<NotifyDbContext> options,
    ITenantContext? tenantContext = null,
    IAuditCollector? auditCollector = null)
    : ModuleDbContextBase<NotifyDbContext>(options, tenantContext, auditCollector)
{
    public const string Schema = "notify";
    protected override string SchemaName => Schema;

    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationMember> ConversationMembers => Set<ConversationMember>();
    public DbSet<Message> Messages => Set<Message>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.ToTable("Notifications");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Type).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Body).HasMaxLength(1000).IsRequired();
            entity.Property(x => x.LinkType).HasMaxLength(64);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.UserId, x.IsRead, x.CreatedAt });
        });

        modelBuilder.Entity<NotificationPreference>(entity =>
        {
            entity.ToTable("NotificationPreferences");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Type).HasMaxLength(64).IsRequired();
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.UserId, x.Type }).IsUnique();
        });

        modelBuilder.Entity<Conversation>(entity =>
        {
            entity.ToTable("Conversations");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.OrganizationId, x.RequestId });
        });

        modelBuilder.Entity<ConversationMember>(entity =>
        {
            entity.ToTable("ConversationMembers");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.ConversationId, x.UserId }).IsUnique();

            entity.HasOne<Conversation>()
                .WithMany()
                .HasForeignKey(x => x.ConversationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Message>(entity =>
        {
            entity.ToTable("Messages");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Body).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.CreatedBy).HasMaxLength(160).IsRequired();
            entity.HasIndex(x => new { x.ConversationId, x.SentAt });

            entity.HasOne<Conversation>()
                .WithMany()
                .HasForeignKey(x => x.ConversationId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public sealed class NotifyDbContextFactory : IDesignTimeDbContextFactory<NotifyDbContext>
{
    public NotifyDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("SUPPLYFLOW_DESIGNTIME_CS")
            ?? "Server=localhost,1433;Database=SupplyFlowDb;User Id=sa;Password=SupplyFlow_LocalDev!2026;TrustServerCertificate=True;Encrypt=False;";
        var optionsBuilder = new DbContextOptionsBuilder<NotifyDbContext>();
        optionsBuilder.UseSqlServer(cs, sql =>
        {
            sql.MigrationsHistoryTable($"__EFMigrationsHistory_{NotifyDbContext.Schema}", NotifyDbContext.Schema);
        });
        return new NotifyDbContext(optionsBuilder.Options);
    }
}
