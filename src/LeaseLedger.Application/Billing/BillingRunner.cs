using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LeaseLedger.Application.Billing;

/// <summary>
/// Bills each lease in its own scope and transaction, so one failing lease (or a clash with a
/// concurrent run) does not stop the others. Used by the daily job and the manual run endpoint.
/// </summary>
public sealed class BillingRunner(IServiceScopeFactory scopeFactory, IBusinessClock clock, ILogger<BillingRunner> logger)
    : IBillingRunner
{
    public async Task<BillingRunSummary> RunAsync(string actor, CancellationToken cancellationToken)
    {
        var today = clock.Today;

        IReadOnlyList<Guid> leaseIds;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            leaseIds = await scope.ServiceProvider.GetRequiredService<BillingService>().GetLeaseIdsToBillAsync(cancellationToken);
        }

        int processed = 0, raised = 0, adjusted = 0, ended = 0, arrears = 0, expiring = 0, failures = 0;
        var amount = 0m;

        foreach (var leaseId in leaseIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<ActorContext>().Set(actor);
                var result = await scope.ServiceProvider.GetRequiredService<BillingService>().BillLeaseAsync(leaseId, today, cancellationToken);
                if (result is null)
                {
                    continue;
                }

                processed++;
                raised += result.RaisedCharges.Count;
                amount += result.AmountRaised;
                adjusted += result.ChargesAdjusted;
                ended += result.LeaseEnded ? 1 : 0;
                arrears += result.WentIntoArrears ? 1 : 0;
                expiring += result.ExpiryNoticeRaised ? 1 : 0;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failures++;
                logger.LogError(ex, "Billing failed for lease {LeaseId} on {Date}", leaseId, today);
            }
        }

        var summary = new BillingRunSummary(today, processed, raised, amount, adjusted, ended, arrears, expiring, failures);
        logger.LogInformation(
            "Billing run for {Date}: {Processed} leases, {Raised} charges raised ({Amount}), {Ended} ended, {Arrears} into arrears, {Expiring} expiry notices, {Failures} failures",
            today, processed, raised, amount, ended, arrears, expiring, failures);
        return summary;
    }
}
