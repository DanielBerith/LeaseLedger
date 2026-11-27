using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Common;

namespace LeaseLedger.Domain.Payments;

/// <summary>Part (or all) of a payment applied to one charge.</summary>
public sealed class PaymentAllocation : Entity, IAuditable
{
    private PaymentAllocation()
    {
    }

    public Guid PaymentId { get; private set; }

    public Guid ChargeId { get; private set; }

    public Guid LeaseId { get; private set; }

    public decimal Amount { get; private set; }

    public DateTimeOffset AllocatedAt { get; private set; }

    Guid IAuditable.AuditLeaseId => LeaseId;

    internal static PaymentAllocation Create(Payment payment, Charge charge, decimal amount, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        PaymentId = payment.Id,
        ChargeId = charge.Id,
        LeaseId = payment.LeaseId,
        Amount = amount,
        AllocatedAt = now,
    };

    internal void Reduce(decimal amount) => Amount -= amount;
}
