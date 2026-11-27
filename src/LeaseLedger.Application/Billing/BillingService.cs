using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Common;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Ledger;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LeaseLedger.Application.Billing;

/// <summary>Loads one lease's ledger, runs <see cref="LeaseBilling"/> on it, and saves the result.</summary>
public sealed class BillingService(ILeaseLedgerDbContext db, IBusinessClock clock, IOptions<BillingOptions> options)
{
    /// <summary>Active leases (for charging) plus any lease that still has unpaid charges (for arrears tracking).</summary>
    public async Task<IReadOnlyList<Guid>> GetLeaseIdsToBillAsync(CancellationToken cancellationToken)
    {
        var active = db.Leases.Where(l => l.Status == LeaseStatus.Active).Select(l => l.Id);
        var withUnpaidCharges = db.Charges.Where(c => !c.IsSettled).Select(c => c.LeaseId);
        return await active.Union(withUnpaidCharges).ToListAsync(cancellationToken);
    }

    public async Task<LeaseBillingResult?> BillLeaseAsync(Guid leaseId, DateOnly today, CancellationToken cancellationToken)
    {
        var lease = await db.Leases.FirstOrDefaultAsync(l => l.Id == leaseId, cancellationToken);
        if (lease is null)
        {
            return null;
        }

        var (charges, payments) = await db.LoadLedgerAsync(leaseId, cancellationToken);
        var result = LeaseBilling.Run(lease, charges, payments, today, options.Value.ExpiryNoticeDays, clock.Now);
        db.Charges.AddRange(result.RaisedCharges);
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }
}
