namespace LeaseLedger.Domain.Payments;

/// <summary>A charge with money still owing, as seen by the allocator.</summary>
public sealed record OpenCharge(Guid ChargeId, DateOnly DueDate, DateOnly ChargeDate, DateTimeOffset CreatedAt, decimal Outstanding);

/// <summary>Money available to allocate: a new payment, or credit left over from an earlier one.</summary>
public sealed record AvailableCredit(Guid PaymentId, DateOnly ReceivedOn, DateTimeOffset RecordedAt, decimal Amount);

public sealed record PlannedAllocation(Guid PaymentId, Guid ChargeId, decimal Amount);

public sealed class AllocationPlan
{
    public required IReadOnlyList<PlannedAllocation> Allocations { get; init; }

    /// <summary>What each charge still owes after the plan is applied.</summary>
    public required IReadOnlyDictionary<Guid, decimal> OutstandingAfter { get; init; }

    /// <summary>What each payment has left unapplied (credit) after the plan is applied.</summary>
    public required IReadOnlyDictionary<Guid, decimal> CreditAfter { get; init; }

    public decimal TotalAllocated => Allocations.Sum(a => a.Amount);

    public decimal RemainingCredit => CreditAfter.Values.Sum();
}

/// <summary>
/// Allocates money to charges, oldest charge first. A part-payment leaves the rest of a charge
/// owing; an overpayment leaves credit on the payment, which goes against the next charge.
/// <para>
/// Charges are ordered by due date, then charge date, then when they were raised. Money is
/// taken oldest payment first. This class has no database access, so it can be tested on its own.
/// </para>
/// </summary>
public static class PaymentAllocator
{
    public static AllocationPlan Allocate(IEnumerable<OpenCharge> charges, IEnumerable<AvailableCredit> credits)
    {
        var orderedCharges = charges
            .Where(c => c.Outstanding > 0)
            .OrderBy(c => c.DueDate)
            .ThenBy(c => c.ChargeDate)
            .ThenBy(c => c.CreatedAt)
            .ThenBy(c => c.ChargeId)
            .ToList();
        var orderedCredits = credits
            .Where(c => c.Amount > 0)
            .OrderBy(c => c.ReceivedOn)
            .ThenBy(c => c.RecordedAt)
            .ThenBy(c => c.PaymentId)
            .ToList();

        var outstanding = orderedCharges.ToDictionary(c => c.ChargeId, c => c.Outstanding);
        var credit = orderedCredits.ToDictionary(c => c.PaymentId, c => c.Amount);
        var allocations = new List<PlannedAllocation>();

        var chargeIndex = 0;
        foreach (var source in orderedCredits)
        {
            while (credit[source.PaymentId] > 0 && chargeIndex < orderedCharges.Count)
            {
                var chargeId = orderedCharges[chargeIndex].ChargeId;
                var amount = Math.Min(credit[source.PaymentId], outstanding[chargeId]);

                allocations.Add(new PlannedAllocation(source.PaymentId, chargeId, amount));
                credit[source.PaymentId] -= amount;
                outstanding[chargeId] -= amount;

                if (outstanding[chargeId] == 0)
                {
                    chargeIndex++;
                }
            }
        }

        return new AllocationPlan
        {
            Allocations = allocations,
            OutstandingAfter = outstanding,
            CreditAfter = credit,
        };
    }
}
