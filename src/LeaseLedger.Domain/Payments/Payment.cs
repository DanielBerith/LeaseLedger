using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Leases;

namespace LeaseLedger.Domain.Payments;

/// <summary>
/// Money received from the renter against a lease. The part not yet allocated to charges
/// (<see cref="UnappliedAmount"/>) is the renter's credit; it is applied to the next charge raised.
/// </summary>
public sealed class Payment : Entity, IAuditable
{
    public const int MaxReferenceLength = 100;
    public const int MaxNotesLength = 1000;

    private readonly List<PaymentAllocation> _allocations = [];

    private Payment()
    {
    }

    public Guid LeaseId { get; private set; }

    public decimal Amount { get; private set; }

    public DateOnly ReceivedOn { get; private set; }

    public PaymentMethod Method { get; private set; }

    public string? Reference { get; private set; }

    public string? Notes { get; private set; }

    public decimal UnappliedAmount { get; private set; }

    public DateTimeOffset RecordedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<PaymentAllocation> Allocations => _allocations;

    public decimal AppliedAmount => Amount - UnappliedAmount;

    Guid IAuditable.AuditLeaseId => LeaseId;

    public static Payment Record(
        Lease lease,
        decimal amount,
        DateOnly receivedOn,
        PaymentMethod method,
        string? reference,
        string? notes,
        DateOnly today,
        DateTimeOffset now)
    {
        if (lease.Status == LeaseStatus.Draft)
        {
            throw DomainException.Conflict("Payment.LeaseNotActivated", "Payments can only be recorded against a lease that has been activated.");
        }

        Money.RequirePositive(amount, "Payment.Amount", "Payment amount");

        if (receivedOn > today)
        {
            throw DomainException.Validation("Payment.ReceivedInFuture", "The payment date cannot be in the future.");
        }

        if (!Enum.IsDefined(method))
        {
            throw DomainException.Validation("Payment.Method", "Unknown payment method.");
        }

        var payment = new Payment
        {
            Id = Guid.NewGuid(),
            LeaseId = lease.Id,
            Amount = amount,
            ReceivedOn = receivedOn,
            Method = method,
            Reference = Guard.Optional(reference, "Payment.Reference", "Reference", MaxReferenceLength),
            Notes = Guard.Optional(notes, "Payment.Notes", "Notes", MaxNotesLength),
            UnappliedAmount = amount,
            RecordedAt = now,
            UpdatedAt = now,
        };

        payment.Raise(new PaymentRecorded(payment.Id, lease.Id, amount, receivedOn, method, now));
        return payment;
    }

    public void AllocateTo(Charge charge, decimal amount, DateTimeOffset now)
    {
        if (charge.LeaseId != LeaseId)
        {
            throw new InvalidOperationException("A payment can only be allocated to charges on its own lease.");
        }

        if (amount <= 0 || amount > UnappliedAmount)
        {
            throw new InvalidOperationException($"Cannot allocate {amount} from payment {Id} with {UnappliedAmount} unapplied.");
        }

        charge.ApplyPayment(amount, now);
        _allocations.Add(PaymentAllocation.Create(this, charge, amount, now));
        UnappliedAmount -= amount;
        UpdatedAt = now;
    }

    /// <summary>
    /// Takes back up to <paramref name="maxAmount"/> of what this payment allocated to <paramref name="charge"/>,
    /// most recent allocation first. The released money becomes credit again. Returns the amount released.
    /// </summary>
    public decimal ReleaseFrom(Charge charge, decimal maxAmount, DateTimeOffset now)
    {
        var released = 0m;
        var allocations = _allocations
            .Where(a => a.ChargeId == charge.Id)
            .OrderByDescending(a => a.AllocatedAt)
            .ToList();

        foreach (var allocation in allocations)
        {
            var take = Math.Min(allocation.Amount, maxAmount - released);
            if (take <= 0)
            {
                break;
            }

            allocation.Reduce(take);
            if (allocation.Amount == 0)
            {
                _allocations.Remove(allocation);
            }

            released += take;
        }

        if (released > 0)
        {
            charge.ReversePayment(released, now);
            UnappliedAmount += released;
            UpdatedAt = now;
        }

        return released;
    }
}
