namespace LeaseLedger.Application.Billing;

public sealed record BillingRunSummary(
    DateOnly Date,
    int LeasesProcessed,
    int ChargesRaised,
    decimal AmountCharged,
    int ChargesAdjusted,
    int LeasesEnded,
    int LeasesWentIntoArrears,
    int ExpiryNoticesRaised,
    int Failures);

/// <summary>Runs the billing pass for every lease that needs it. Safe to run any number of times a day.</summary>
public interface IBillingRunner
{
    Task<BillingRunSummary> RunAsync(string actor, CancellationToken cancellationToken);
}
