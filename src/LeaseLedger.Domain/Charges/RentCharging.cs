using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Rent;

namespace LeaseLedger.Domain.Charges;

/// <summary>
/// Decides which rent charges a lease should have raised by a given day.
/// <para>
/// Each month from the lease's billing start up to the current month is billable, so a month
/// missed because the job did not run is caught up the next time it does. A month that already
/// has a rent charge is never charged again, even if that charge was later reduced.
/// The database backs this with a unique index on (lease, month) for rent charges.
/// </para>
/// </summary>
public static class RentCharging
{
    /// <summary>Schedule lines that should have been charged by <paramref name="today"/>.</summary>
    public static IEnumerable<RentScheduleLine> BillableLines(Lease lease, DateOnly today)
    {
        if (lease.BillingStartDate is not { } billingStart)
        {
            yield break;
        }

        var terms = lease.Terms;
        var lastMonth = Dates.Min(today, terms.EndDate).FirstOfMonth();
        for (var month = billingStart.FirstOfMonth(); month <= lastMonth; month = month.AddMonths(1))
        {
            if (RentSchedule.ForMonth(terms, month) is { Amount: > 0 } line && line.PeriodEnd >= billingStart)
            {
                yield return line;
            }
        }
    }

    /// <summary>Creates the rent charges that are due but not yet raised. Returns an empty list if there are none.</summary>
    public static IReadOnlyList<Charge> RaiseMissing(Lease lease, IEnumerable<Charge> existingCharges, DateOnly today, DateTimeOffset now)
    {
        var monthsAlreadyCharged = existingCharges
            .Where(c => c.LeaseId == lease.Id && c.Type == ChargeType.Rent && c.BillingMonth is not null)
            .Select(c => c.BillingMonth!.Value)
            .ToHashSet();

        var raised = new List<Charge>();
        foreach (var line in BillableLines(lease, today))
        {
            if (monthsAlreadyCharged.Add(line.Month))
            {
                raised.Add(Charge.ForRent(lease.Id, line, now));
            }
        }

        return raised;
    }
}
