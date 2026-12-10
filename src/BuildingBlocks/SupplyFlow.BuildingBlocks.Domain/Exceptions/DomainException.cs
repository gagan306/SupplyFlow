namespace SupplyFlow.BuildingBlocks.Domain.Exceptions;

public class DomainException(string message, string code = "domain_error", int statusCode = 400) : Exception(message)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
}

public sealed class ForbiddenAccessException(string message = "You do not have permission to access this resource.")
    : DomainException(message, "forbidden", 403);

public sealed class ResourceNotFoundException(string message)
    : DomainException(message, "not_found", 404);

public sealed class ConcurrencyConflictException(string message = "The record was modified by another user. Please refresh and retry.")
    : DomainException(message, "concurrency_conflict", 409);
