namespace LeaseLedger.Application.Common;

public sealed class NotFoundException(string resource, Guid id)
    : Exception($"{resource} {id} was not found.")
{
    public string Resource { get; } = resource;

    public Guid ResourceId { get; } = id;
}

/// <summary>The request is malformed or incomplete (as opposed to breaking a business rule).</summary>
public sealed class RequestValidationException : Exception
{
    public RequestValidationException(string field, string message)
        : base(message)
    {
        Errors = new Dictionary<string, string[]> { [field] = [message] };
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
}

/// <summary>Someone else changed the same data at the same time. The client can reload and retry.</summary>
public sealed class ConcurrencyConflictException(string message, Exception? innerException = null)
    : Exception(message, innerException);
