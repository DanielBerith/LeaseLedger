using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Common;
using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Ledger;
using LeaseLedger.Domain.Payments;
using Microsoft.EntityFrameworkCore;

namespace LeaseLedger.Application.Payments;

public sealed class PaymentService(ILeaseLedgerDbContext db, IBusinessClock clock)
{
    /// <summary>
    /// Records a payment and allocates it to the oldest unpaid charges first.
    /// Anything left over stays on the payment as credit for the next charge.
    /// </summary>
    public async Task<PaymentDto> RecordAsync(Guid leaseId, RecordPaymentRequest request, CancellationToken cancellationToken)
    {
        var lease = await db.Leases.FirstOrDefaultAsync(l => l.Id == leaseId, cancellationToken)
            ?? throw new NotFoundException("Lease", leaseId);

        var today = clock.Today;
        var now = clock.Now;
        var payment = Payment.Record(
            lease,
            request.Amount,
            request.ReceivedOn ?? today,
            request.Method,
            request.Reference,
            request.Notes,
            today,
            now);

        var (charges, payments) = await db.LoadLedgerAsync(leaseId, cancellationToken);
        payments.Add(payment);
        db.Payments.Add(payment);

        LeaseAccount.ApplyCredit(charges, payments, now);
        var overdue = LeaseAccount.Overdue(charges, today);
        lease.UpdateArrearsStatus(overdue.Amount, overdue.OldestDueDate, today, now);

        await db.SaveChangesAsync(cancellationToken);
        return ToDto(payment, charges.ToDictionary(c => c.Id));
    }

    public async Task<PaymentDto> GetAsync(Guid leaseId, Guid paymentId, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.AsNoTracking()
            .Include(p => p.Allocations)
            .FirstOrDefaultAsync(p => p.Id == paymentId && p.LeaseId == leaseId, cancellationToken)
            ?? throw new NotFoundException("Payment", paymentId);

        var chargeIds = payment.Allocations.Select(a => a.ChargeId).Distinct().ToList();
        var charges = await db.Charges.AsNoTracking()
            .Where(c => chargeIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);

        return ToDto(payment, charges);
    }

    public async Task<IReadOnlyList<PaymentDto>> ListAsync(Guid leaseId, CancellationToken cancellationToken)
    {
        if (!await db.Leases.AnyAsync(l => l.Id == leaseId, cancellationToken))
        {
            throw new NotFoundException("Lease", leaseId);
        }

        var payments = await db.Payments.AsNoTracking()
            .Include(p => p.Allocations)
            .Where(p => p.LeaseId == leaseId)
            .ToListAsync(cancellationToken);
        var charges = await db.Charges.AsNoTracking()
            .Where(c => c.LeaseId == leaseId)
            .ToDictionaryAsync(c => c.Id, cancellationToken);

        return payments
            .OrderBy(p => p.ReceivedOn)
            .ThenBy(p => p.RecordedAt)
            .Select(p => ToDto(p, charges))
            .ToList();
    }

    private static PaymentDto ToDto(Payment payment, IReadOnlyDictionary<Guid, Charge> charges) => new(
        payment.Id,
        payment.LeaseId,
        payment.Amount,
        payment.ReceivedOn,
        payment.Method,
        payment.Reference,
        payment.Notes,
        payment.AppliedAmount,
        payment.UnappliedAmount,
        payment.RecordedAt,
        payment.Allocations
            .OrderBy(a => charges[a.ChargeId].DueDate)
            .ThenBy(a => a.AllocatedAt)
            .Select(a => new PaymentAllocationDto(
                a.ChargeId,
                charges[a.ChargeId].Description,
                charges[a.ChargeId].DueDate,
                a.Amount,
                a.AllocatedAt))
            .ToList());
}
