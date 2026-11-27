using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Payments;

namespace LeaseLedger.Domain.Ledger;

public sealed record LeaseBillingResult(
    IReadOnlyList<Charge> RaisedCharges,
    int ChargesAdjusted,
    bool LeaseEnded,
    bool WentIntoArrears,
    bool ExpiryNoticeRaised)
{
    public static readonly LeaseBillingResult Nothing = new([], 0, false, false, false);

    public decimal AmountRaised => RaisedCharges.Sum(c => c.Amount);
}

/// <summary>
/// One lease's daily billing pass, in memory. It is safe to run any number of times a day:
/// <list type="number">
/// <item>if the lease was terminated, reduce charges for days after the termination date;</item>
/// <item>raise any rent charges that are due and not yet raised;</item>
/// <item>apply available credit to unpaid charges;</item>
/// <item>update the arrears flag (raising an event when the lease first goes into arrears);</item>
/// <item>raise the expiry notice once, if the end date is close;</item>
/// <item>move the lease to Ended once its last day has passed.</item>
/// </list>
/// </summary>
public static class LeaseBilling
{
    public static LeaseBillingResult Run(
        Lease lease,
        IReadOnlyCollection<Charge> existingCharges,
        IReadOnlyCollection<Payment> payments,
        DateOnly today,
        int expiryNoticeDays,
        DateTimeOffset now)
    {
        if (lease.Status == LeaseStatus.Draft)
        {
            return LeaseBillingResult.Nothing;
        }

        var adjusted = LeaseAccount.ApplyTermination(lease, existingCharges, payments, now);
        var raised = RentCharging.RaiseMissing(lease, existingCharges, today, now);
        var allCharges = existingCharges.Concat(raised).ToList();

        LeaseAccount.ApplyCredit(allCharges, payments, now);

        var wasInArrears = lease.ArrearsSince is not null;
        var overdue = LeaseAccount.Overdue(allCharges, today);
        lease.UpdateArrearsStatus(overdue.Amount, overdue.OldestDueDate, today, now);
        var wentIntoArrears = !wasInArrears && lease.ArrearsSince is not null;

        var expiryNoticeRaised = lease.RaiseExpiryNoticeIfDue(today, expiryNoticeDays, now);

        var ended = false;
        if (lease.Status == LeaseStatus.Active && lease.EffectiveEndDate < today)
        {
            lease.MarkEnded(today, now);
            ended = true;
        }

        return new LeaseBillingResult(raised, adjusted, ended, wentIntoArrears, expiryNoticeRaised);
    }
}
