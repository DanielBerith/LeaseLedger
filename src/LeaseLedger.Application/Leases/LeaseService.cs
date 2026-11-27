using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Common;
using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Ledger;
using LeaseLedger.Domain.Rent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LeaseLedger.Application.Leases;

public sealed class LeaseService(ILeaseLedgerDbContext db, IBusinessClock clock, IOptions<BillingOptions> billingOptions)
{
    public const int MaxPageSize = 100;

    public async Task<LeaseDto> CreateAsync(LeaseRequest request, CancellationToken cancellationToken)
    {
        var (startDate, endDate) = RequireDates(request);
        await EnsureReferencesExistAsync(request.UnitId, request.RenterId, cancellationToken);

        var lease = Lease.CreateDraft(
            request.UnitId,
            request.RenterId,
            startDate,
            endDate,
            request.MonthlyRent,
            request.PaymentDueDay,
            request.AnnualEscalationPercent,
            request.Notes,
            clock.Now);

        db.Leases.Add(lease);
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(lease.Id, cancellationToken);
    }

    public async Task<LeaseDto> UpdateAsync(Guid id, LeaseRequest request, CancellationToken cancellationToken)
    {
        var lease = await FindTrackedAsync(id, cancellationToken);
        var (startDate, endDate) = RequireDates(request);
        if (lease.Status == LeaseStatus.Draft)
        {
            await EnsureReferencesExistAsync(request.UnitId, request.RenterId, cancellationToken);
        }

        lease.Update(
            request.UnitId,
            request.RenterId,
            startDate,
            endDate,
            request.MonthlyRent,
            request.PaymentDueDay,
            request.AnnualEscalationPercent,
            request.Notes,
            clock.Now);

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<LeaseDto> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await LeaseReadModel.Rows(db).FirstOrDefaultAsync(r => r.Lease.Id == id, cancellationToken)
            ?? throw new NotFoundException("Lease", id);
        return LeaseReadModel.ToDto(row, clock.Today);
    }

    public async Task<PagedResult<LeaseDto>> ListAsync(LeaseListQuery query, CancellationToken cancellationToken)
    {
        if (query.Page < 1)
        {
            throw new RequestValidationException("page", "Page must be 1 or more.");
        }

        if (query.PageSize is < 1 or > MaxPageSize)
        {
            throw new RequestValidationException("pageSize", $"Page size must be between 1 and {MaxPageSize}.");
        }

        var rows = LeaseReadModel.Rows(db);
        if (query.Status is { } status)
        {
            rows = rows.Where(r => r.Lease.Status == status);
        }

        if (query.PropertyId is { } propertyId)
        {
            rows = rows.Where(r => r.PropertyId == propertyId);
        }

        if (query.UnitId is { } unitId)
        {
            rows = rows.Where(r => r.Lease.UnitId == unitId);
        }

        if (query.RenterId is { } renterId)
        {
            rows = rows.Where(r => r.Lease.RenterId == renterId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = QueryHelpers.ContainsPattern(query.Search);
            rows = rows.Where(r =>
                EF.Functions.Like(r.RenterName, pattern, QueryHelpers.LikeEscape)
                || EF.Functions.Like(r.UnitLabel, pattern, QueryHelpers.LikeEscape)
                || EF.Functions.Like(r.PropertyName, pattern, QueryHelpers.LikeEscape));
        }

        var totalCount = await rows.CountAsync(cancellationToken);
        var page = await rows
            .OrderByDescending(r => r.Lease.StartDate)
            .ThenBy(r => r.Lease.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        var today = clock.Today;
        return new PagedResult<LeaseDto>(
            page.Select(r => LeaseReadModel.ToDto(r, today)).ToList(),
            query.Page,
            query.PageSize,
            totalCount);
    }

    /// <summary>
    /// Activates a draft. Rejected if another active lease on the unit overlaps its dates.
    /// The current month's rent is charged straight away rather than waiting for the nightly run.
    /// </summary>
    public async Task<LeaseDto> ActivateAsync(Guid id, CancellationToken cancellationToken)
    {
        var lease = await FindTrackedAsync(id, cancellationToken);
        var unit = await db.Units.FirstAsync(u => u.Id == lease.UnitId, cancellationToken);
        var activeLeasesOnUnit = await db.Leases
            .Where(l => l.UnitId == lease.UnitId && l.Id != lease.Id && l.Status == LeaseStatus.Active)
            .ToListAsync(cancellationToken);

        var today = clock.Today;
        var now = clock.Now;
        lease.Activate(today, activeLeasesOnUnit, now);
        unit.RecordLeaseActivation(now);
        await BillAsync(lease, today, now, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    /// <summary>
    /// Terminates an active lease early. Rent after the termination date is taken off
    /// (the final month prorated) and anything already paid for those days becomes credit.
    /// </summary>
    public async Task<LeaseDto> TerminateAsync(Guid id, TerminateLeaseRequest request, CancellationToken cancellationToken)
    {
        var lease = await FindTrackedAsync(id, cancellationToken);
        var today = clock.Today;
        var now = clock.Now;

        lease.Terminate(request.Reason, request.EffectiveDate ?? Dates.Min(today, lease.EndDate), today, now);
        await BillAsync(lease, today, now, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<RentScheduleDto> GetRentScheduleAsync(Guid id, CancellationToken cancellationToken)
    {
        var lease = await db.Leases.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, cancellationToken)
            ?? throw new NotFoundException("Lease", id);

        var terms = lease.Terms;
        var months = RentSchedule.Build(terms);

        return new RentScheduleDto(
            lease.Id,
            lease.StartDate,
            lease.EndDate,
            lease.EffectiveEndDate,
            lease.MonthlyRent,
            lease.AnnualEscalationPercent,
            lease.PaymentDueDay,
            billingOptions.Value.Currency,
            months.Sum(m => m.Amount),
            RentSchedule.Rates(terms).Select(r => new RentRateDto(r.LeaseYear, r.EffectiveFrom, r.MonthlyRent)).ToList(),
            months.Select(m => new RentScheduleMonthDto(
                    m.Month.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
                    m.PeriodStart,
                    m.PeriodEnd,
                    m.DaysBilled,
                    m.DaysInMonth,
                    m.IsProrated,
                    m.IncludesEscalation,
                    m.Amount,
                    m.DueDate,
                    m.Segments.Select(s => new RentSegmentDto(s.From, s.To, s.Days, s.MonthlyRate)).ToList()))
                .ToList());
    }

    private async Task BillAsync(Lease lease, DateOnly today, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (charges, payments) = await db.LoadLedgerAsync(lease.Id, cancellationToken);
        var result = LeaseBilling.Run(lease, charges, payments, today, billingOptions.Value.ExpiryNoticeDays, now);
        db.Charges.AddRange(result.RaisedCharges);
    }

    private async Task<Lease> FindTrackedAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Leases.FirstOrDefaultAsync(l => l.Id == id, cancellationToken)
        ?? throw new NotFoundException("Lease", id);

    private async Task EnsureReferencesExistAsync(Guid unitId, Guid renterId, CancellationToken cancellationToken)
    {
        if (unitId != Guid.Empty && !await db.Units.AnyAsync(u => u.Id == unitId, cancellationToken))
        {
            throw new RequestValidationException("unitId", $"Unit {unitId} does not exist.");
        }

        if (renterId != Guid.Empty && !await db.Renters.AnyAsync(r => r.Id == renterId, cancellationToken))
        {
            throw new RequestValidationException("renterId", $"Renter {renterId} does not exist.");
        }
    }

    private static (DateOnly StartDate, DateOnly EndDate) RequireDates(LeaseRequest request) =>
        (request.StartDate ?? throw new RequestValidationException("startDate", "Start date is required."),
         request.EndDate ?? throw new RequestValidationException("endDate", "End date is required."));
}
