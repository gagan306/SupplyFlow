using SupplyFlow.BuildingBlocks.Domain.Entities;

namespace SupplyFlow.Modules.Notifications.Domain;

public enum ConversationType
{
    Direct = 1,
    Group = 2,
    RequestThread = 3
}

public sealed class Notification : BaseEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long UserId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string? LinkType { get; set; }
    public long? LinkId { get; set; }
    public bool IsRead { get; set; }
    public DateTime? ReadAt { get; set; }
}

public sealed class NotificationPreference : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long UserId { get; set; }
    public string Type { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
}

public sealed class Conversation : AuditableEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public ConversationType ConversationType { get; set; }
    public string Title { get; set; } = string.Empty;
    public long? RequestId { get; set; }
}

public sealed class ConversationMember : BaseEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long ConversationId { get; set; }
    public long UserId { get; set; }
    public DateTime? LastReadAt { get; set; }
}

public sealed class Message : BaseEntity, ITenantEntity
{
    public long OrganizationId { get; set; }
    public long ConversationId { get; set; }
    public long SenderId { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
    public DateTime? EditedAt { get; set; }
    public bool IsDeleted { get; set; }
}
