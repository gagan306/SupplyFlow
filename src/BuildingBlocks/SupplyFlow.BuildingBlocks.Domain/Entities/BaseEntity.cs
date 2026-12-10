namespace SupplyFlow.BuildingBlocks.Domain.Entities;

public abstract class BaseEntity
{
    public long Id { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedBy { get; set; } = "system";
}

public abstract class AuditableEntity : BaseEntity
{
    public DateTime? UpdatedAt { get; set; }
    public bool IsDeleted { get; set; }
}

public interface ITenantEntity
{
    long OrganizationId { get; set; }
}
