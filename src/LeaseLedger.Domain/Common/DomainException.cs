namespace LeaseLedger.Domain.Common;

public enum DomainErrorKind
{
    /// <summary>The input itself is invalid (for example, rent of zero).</summary>
    Validation,

    /// <summary>The input is valid but not allowed in the current state (for example, activating an active lease).</summary>
    Conflict,
}

/// <summary>A business rule was broken. <see cref="Code"/> is stable and safe to show to API clients.</summary>
public sealed class DomainException : Exception
{
    private DomainException(DomainErrorKind kind, string code, string message)
        : base(message)
    {
        Kind = kind;
        Code = code;
    }

    public DomainErrorKind Kind { get; }

    public string Code { get; }

    public static DomainException Validation(string code, string message) => new(DomainErrorKind.Validation, code, message);

    public static DomainException Conflict(string code, string message) => new(DomainErrorKind.Conflict, code, message);
}
