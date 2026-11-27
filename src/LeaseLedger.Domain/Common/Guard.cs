namespace LeaseLedger.Domain.Common;

internal static class Guard
{
    public static string Required(string? value, string code, string label, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw DomainException.Validation(code, $"{label} is required.");
        }

        return MaxLength(value.Trim(), code, label, maxLength);
    }

    public static string? Optional(string? value, string code, string label, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : MaxLength(value.Trim(), code, label, maxLength);

    private static string MaxLength(string value, string code, string label, int maxLength) =>
        value.Length <= maxLength
            ? value
            : throw DomainException.Validation(code, $"{label} must be at most {maxLength} characters.");
}
