using System.Globalization;
using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Payments;
using LeaseLedger.Domain.Rent;

namespace LeaseLedger.Domain.Ledger;

public sealed record OverdueSummary(decimal Amount, int ChargeCount, DateOnly? OldestDueDate)
{
    public static readonly OverdueSummary None = new(0m, 0, null);

    public int DaysOverdue(DateOnly today) => OldestDueDate is { } due ? due.DaysUntil(today) : 0;
}

/// <summary>
/// Operations on one lease's charges and payments, held in memory. No database access.
/// </summary>
public static class LeaseAccount
{
    /// <summary>
    /// Applies all unapplied money (new payments and earlier credit) to unpaid charges, oldest first.
    /// </summary>
    public static AllocationPlan ApplyCredit(IReadOnlyCollection<Charge> charges, IReadOnlyCollection<Payment> payments, DateTimeOffset now)
    {
        var plan = PaymentAllocator.Allocate(
            charges.Select(c => new OpenCharge(c.Id, c.DueDate, c.ChargeDate, c.CreatedAt, c.Outstanding)),
            payments.Select(p => new AvailableCredit(p.Id, p.ReceivedOn, p.RecordedAt, p.UnappliedAmount)));

        if (plan.Allocations.Count == 0)
        {
            return plan;
        }

        var chargesById = charges.ToDictionary(c => c.Id);
        var paymentsById = payments.ToDictionary(p => p.Id);
        foreach (var allocation in plan.Allocations)
        {
            paymentsById[allocation.PaymentId].AllocateTo(chargesById[allocation.ChargeId], allocation.Amount, now);
        }

        return plan;
    }

    public static OverdueSummary Overdue(IEnumerable<Charge> charges, DateOnly today)
    {
        var overdue = charges.Where(c => c.IsOverdueOn(today)).ToList();
        return overdue.Count == 0
            ? OverdueSummary.None
            : new OverdueSummary(overdue.Sum(c => c.Outstanding), overdue.Count, overdue.Min(c => c.DueDate));
    }

    /// <summary>
    /// After an early termination, reduces rent charges for days after the termination date
    /// (prorating the final month, and taking months after it to zero). Payments already
    /// allocated above the new amounts are released back to credit. Returns the number of charges changed.
    /// </summary>
    public static int ApplyTermination(Lease lease, IReadOnlyCollection<Charge> charges, IReadOnlyCollection<Payment> payments, DateTimeOffset now)
    {
        if (lease.Status != LeaseStatus.Terminated || lease.TerminationDate is not { } terminatedOn)
        {
            return 0;
        }

        var terms = lease.Terms;
        var adjusted = 0;
        foreach (var charge in charges.Where(c => c.LeaseId == lease.Id && c.Type == ChargeType.Rent && c.BillingMonth is not null))
        {
            var expected = RentSchedule.ForMonth(terms, charge.BillingMonth!.Value)?.Amount ?? 0m;
            if (expected >= charge.Amount)
            {
                continue;
            }

            if (charge.AmountPaid > expected)
            {
                ReleasePayments(charge, charge.AmountPaid - expected, payments, now);
            }

            var note = string.Create(
                CultureInfo.InvariantCulture,
                $"Reduced from {charge.Amount:0.00} because the lease was terminated effective {terminatedOn:yyyy-MM-dd}.");
            charge.ReduceTo(expected, note, now);
            adjusted++;
        }

        return adjusted;
    }

    private static void ReleasePayments(Charge charge, decimal amount, IReadOnlyCollection<Payment> payments, DateTimeOffset now)
    {
        var remaining = amount;
        var contributors = payments
            .Where(p => p.Allocations.Any(a => a.ChargeId == charge.Id))
            .OrderByDescending(p => p.ReceivedOn)
            .ThenByDescending(p => p.RecordedAt);

        foreach (var payment in contributors)
        {
            if (remaining <= 0)
            {
                break;
            }

            remaining -= payment.ReleaseFrom(charge, remaining, now);
        }
    }
}
