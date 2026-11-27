namespace LeaseLedger.Application.Common;

public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    /// <summary>Time zone that decides what "today" is (IANA or Windows id). Defaults to UTC.</summary>
    public string TimeZone { get; set; } = "UTC";

    /// <summary>The single currency all amounts are in, shown on statements and reports.</summary>
    public string Currency { get; set; } = "USD";

    /// <summary>How many days before a lease ends to raise <c>LeaseNearingExpiry</c>.</summary>
    public int ExpiryNoticeDays { get; set; } = 60;
}
