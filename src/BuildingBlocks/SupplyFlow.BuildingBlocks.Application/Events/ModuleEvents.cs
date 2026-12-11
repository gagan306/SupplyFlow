namespace SupplyFlow.BuildingBlocks.Application.Events;

// Cross-module integration events. They live in BuildingBlocks so that a publishing
// module never has to reference a consuming module. Payloads are plain records so they
// can also be persisted in the transactional outbox and replayed later.

public sealed record LoanCheckedOutEvent(
    long OrganizationId,
    long LoanId,
    long AssetId,
    long BorrowerUserId,
    string AssetTag,
    DateTime DueAt,
    DateTime OccurredAtUtc) : IModuleEvent;

public sealed record LoanReturnedEvent(
    long OrganizationId,
    long LoanId,
    long AssetId,
    long BorrowerUserId,
    string AssetTag,
    string ConditionIn,
    DateTime OccurredAtUtc) : IModuleEvent;

public sealed record LoanOverdueEvent(
    long OrganizationId,
    long LoanId,
    long AssetId,
    long BorrowerUserId,
    string AssetTag,
    DateTime DueAt,
    DateTime OccurredAtUtc) : IModuleEvent;

public sealed record SupplyRequestSubmittedEvent(
    long OrganizationId,
    long RequestId,
    string RequestNumber,
    long RequestedBy,
    long RequestingUnitId,
    long SupplyingUnitId,
    int LineCount,
    DateTime OccurredAtUtc) : IModuleEvent;

public sealed record SupplyRequestDecidedEvent(
    long OrganizationId,
    long RequestId,
    string RequestNumber,
    long RequesterId,
    long ApproverId,
    string Decision,
    string Comment,
    DateTime OccurredAtUtc) : IModuleEvent;

public sealed record SupplyRequestDispatchedEvent(
    long OrganizationId,
    long RequestId,
    string RequestNumber,
    long RequesterId,
    long ShipmentId,
    int LineCount,
    DateTime OccurredAtUtc) : IModuleEvent;

public sealed record SupplyRequestReceivedEvent(
    long OrganizationId,
    long RequestId,
    string RequestNumber,
    long RequesterId,
    long ShipmentId,
    DateTime OccurredAtUtc) : IModuleEvent;

public sealed record LowStockDetectedEvent(
    long OrganizationId,
    long ItemId,
    string ItemName,
    long LocationId,
    string LocationName,
    decimal AvailableQty,
    decimal ReorderLevel,
    IReadOnlyList<long> RecipientUserIds,
    DateTime OccurredAtUtc) : IModuleEvent;

public sealed record ChatMessageSentEvent(
    long OrganizationId,
    long ConversationId,
    long SenderId,
    string SenderName,
    string Body,
    DateTime OccurredAtUtc) : IModuleEvent;
