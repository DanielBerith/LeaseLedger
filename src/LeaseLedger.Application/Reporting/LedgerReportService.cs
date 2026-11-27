using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Common;
using LeaseLedger.Application.Leases;
using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Ledger;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LeaseLedger.Application.Reporting;

/// <remarks>
/// Money is summed in memory rather than in SQL, because SQLite stores decimals as text.
/// The amount of data per lease is small; revisit when moving to a server database.
/// </remarks>
public sealed class LedgerReportService(ILeaseLedgerDbContext db, IBusinessClock clock, IOptions<BillingOptions> options)
{
    public const int MaxExpiryWindowDays = 3650;

    public async Task<StatementDto> GetStatementAsync(Guid leaseId, CancellationToken cancellationToken)
    {
        var header = await LeaseReadModel.Rows(db).FirstOrDefaultAsync(r => r.Lease.Id == leaseId, cancellationToken)
            ?? throw new NotFoundException("Lease", leaseId);

        var charges = await db.Charges.AsNoTracking().Where(c => c.LeaseId == leaseId).ToListAsync(cancellationToken);
        var payments = await db.Payments.AsNoTracking().Where(p => p.LeaseId == leaseId).ToListAsync(cancellationToken);
        var today = clock.Today;

        var entries = charges
            .Select(c => new
            {
                Date = c.ChargeDate,
                Kind = StatementLineKind.Charge,
                Stamp = c.CreatedAt,
                Line = new StatementLineDto(c.ChargeDate, StatementLineKind.Charge, c.Id, c.Description, c.Amount, null, 0m, c.DueDate, c.Outstanding, c.AdjustmentNote),
            })
            .Concat(payments.Select(p => new
            {
                Date = p.ReceivedOn,
                Kind = StatementLineKind.Payment,
                Stamp = p.RecordedAt,
                Line = new StatementLineDto(p.ReceivedOn, StatementLineKind.Payment, p.Id, $"Payment ({p.Method})", null, p.Amount, 0m, null, null, p.Reference),
            }))
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Kind)
            .ThenBy(e => e.Stamp);

        var balance = 0m;
        var lines = new List<StatementLineDto>();
        foreach (var entry in entries)
        {
            balance += (entry.Line.Charge ?? 0m) - (entry.Line.Payment ?? 0m);
            lines.Add(entry.Line with { Balance = balance });
        }

        var overdue = LeaseAccount.Overdue(charges, today);
        return new StatementDto(
            leaseId,
            header.Lease.Status,
            header.RenterName,
            header.PropertyName,
            header.UnitLabel,
            options.Value.Currency,
            today,
            charges.Sum(c => c.Amount),
            payments.Sum(p => p.Amount),
            balance,
            payments.Sum(p => p.UnappliedAmount),
            overdue.Amount,
            overdue.DaysOverdue(today),
            lines);
    }

    /// <summary>Leases with charges past their due date, most overdue first.</summary>
    public async Task<ArrearsReportDto> GetArrearsAsync(Guid? propertyId, int? minDaysOverdue, CancellationToken cancellationToken)
    {
        if (minDaysOverdue is < 0)
        {
            throw new RequestValidationException("minDaysOverdue", "Minimum days overdue cannot be negative.");
        }

        var today = clock.Today;
        var unpaid = await db.Charges.AsNoTracking().Where(c => !c.IsSettled).ToListAsync(cancellationToken);
        var overdueByLease = unpaid.Where(c => c.IsOverdueOn(today)).GroupBy(c => c.LeaseId).ToDictionary(g => g.Key, g => g.ToList());
        var leaseIds = overdueByLease.Keys.ToList();

        var headersQuery = LeaseReadModel.Rows(db).Where(r => leaseIds.Contains(r.Lease.Id));
        if (propertyId is { } property)
        {
            headersQuery = headersQuery.Where(r => r.PropertyId == property);
        }

        var headers = await headersQuery.ToListAsync(cancellationToken);
        var outstandingByLease = unpaid.GroupBy(c => c.LeaseId).ToDictionary(g => g.Key, g => g.Sum(c => c.Outstanding));

        var items = headers
            .Select(h =>
            {
                var overdue = overdueByLease[h.Lease.Id];
                var oldestDue = overdue.Min(c => c.DueDate);
                return new ArrearsItemDto(
                    h.Lease.Id,
                    h.Lease.Status,
                    h.Lease.RenterId,
                    h.RenterName,
                    h.PropertyId,
                    h.PropertyName,
                    h.Lease.UnitId,
                    h.UnitLabel,
                    overdue.Sum(c => c.Outstanding),
                    oldestDue.DaysUntil(today),
                    oldestDue,
                    outstandingByLease[h.Lease.Id],
                    overdue
                        .OrderBy(c => c.DueDate)
                        .Select(c => new OverdueChargeDto(c.Id, c.Description, c.DueDate, c.DueDate.DaysUntil(today), c.Amount, c.Outstanding))
                        .ToList());
            })
            .Where(i => minDaysOverdue is null || i.DaysOverdue >= minDaysOverdue)
            .OrderByDescending(i => i.DaysOverdue)
            .ThenByDescending(i => i.OverdueAmount)
            .ToList();

        return new ArrearsReportDto(today, options.Value.Currency, items.Sum(i => i.OverdueAmount), items.Count, items);
    }

    /// <summary>Active leases whose last day falls within the next <paramref name="days"/> days (today included).</summary>
    public async Task<IReadOnlyList<ExpiringLeaseDto>> GetExpiringAsync(int days, CancellationToken cancellationToken)
    {
        if (days is < 0 or > MaxExpiryWindowDays)
        {
            throw new RequestValidationException("days", $"Days must be between 0 and {MaxExpiryWindowDays}.");
        }

        var today = clock.Today;
        var until = today.AddDays(days);
        var rows = await LeaseReadModel.Rows(db)
            .Where(r => r.Lease.Status == LeaseStatus.Active && r.Lease.EndDate >= today && r.Lease.EndDate <= until)
            .OrderBy(r => r.Lease.EndDate)
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new ExpiringLeaseDto(
                r.Lease.Id,
                r.Lease.RenterId,
                r.RenterName,
                r.PropertyId,
                r.PropertyName,
                r.Lease.UnitId,
                r.UnitLabel,
                r.Lease.StartDate,
                r.Lease.EndDate,
                today.DaysUntil(r.Lease.EndDate),
                LeaseReadModel.CurrentMonthlyRent(r.Lease, today)))
            .ToList();
    }
}
