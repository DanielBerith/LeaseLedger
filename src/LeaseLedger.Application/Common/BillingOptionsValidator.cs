using Microsoft.Extensions.Options;

namespace LeaseLedger.Application.Common;

/// <summary>
/// Checks the billing settings when the app starts, so a typo in the time zone or currency
/// fails fast with a clear message instead of surfacing later as a confusing error.
/// </summary>
public sealed class BillingOptionsValidator : IValidateOptions<BillingOptions>
{
    public const int MaxExpiryNoticeDays = 365;

    public ValidateOptionsResult Validate(string? name, BillingOptions options)
    {
        var failures = new List<string>();

        if (!IsKnownTimeZone(options.TimeZone))
        {
            failures.Add($"{BillingOptions.SectionName}:TimeZone '{options.TimeZone}' is not a known time zone. Use an IANA id such as 'Europe/London' or 'UTC'.");
        }

        if (options.Currency is not { Length: 3 } currency || !currency.All(char.IsAsciiLetterUpper))
        {
            failures.Add($"{BillingOptions.SectionName}:Currency must be a three-letter ISO 4217 code in capitals, such as 'USD'.");
        }

        if (options.ExpiryNoticeDays is < 0 or > MaxExpiryNoticeDays)
        {
            failures.Add($"{BillingOptions.SectionName}:ExpiryNoticeDays must be between 0 and {MaxExpiryNoticeDays}.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsKnownTimeZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return false;
        }
    }
}
