namespace LeaseLedger.Domain.Common;

/// <summary>
/// Money is a plain <see cref="decimal"/> in a single currency, always held to two decimal places.
/// Midpoints round away from zero (2.345 becomes 2.35), which is how people expect money to round.
/// </summary>
public static class Money
{
    public const int Scale = 2;

    public static decimal Round(decimal amount) => Math.Round(amount, Scale, MidpointRounding.AwayFromZero);

    public static bool HasValidScale(decimal amount) => amount == Round(amount);

    /// <summary>Validates an amount entered by a user: positive and no more than two decimal places.</summary>
    public static decimal RequirePositive(decimal amount, string code, string label)
    {
        if (amount <= 0)
        {
            throw DomainException.Validation(code, $"{label} must be greater than zero.");
        }

        if (!HasValidScale(amount))
        {
            throw DomainException.Validation(code, $"{label} can have at most two decimal places.");
        }

        return amount;
    }
}
