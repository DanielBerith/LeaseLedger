using LeaseLedger.Application.Abstractions;
using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Rent;
using Microsoft.EntityFrameworkCore;

namespace LeaseLedger.Application.Leases;

internal sealed class LeaseRow
{
    public required Lease Lease { get; init; }

    public required string UnitLabel { get; init; }

    public required Guid PropertyId { get; init; }

    public required string PropertyName { get; init; }

    public required string RenterName { get; init; }
}

/// <summary>Leases joined with their unit, property and renter, shared by lease queries and reports.</summary>
internal static class LeaseReadModel
{
    public static IQueryable<LeaseRow> Rows(ILeaseLedgerDbContext db) =>
        from lease in db.Leases.AsNoTracking()
        join unit in db.Units.AsNoTracking() on lease.UnitId equals unit.Id
        join property in db.Properties.AsNoTracking() on unit.PropertyId equals property.Id
        join renter in db.Renters.AsNoTracking() on lease.RenterId equals renter.Id
        select new LeaseRow
        {
            Lease = lease,
            UnitLabel = unit.Label,
            PropertyId = property.Id,
            PropertyName = property.Name,
            RenterName = renter.Name,
        };

    /// <summary>The monthly rent in force today (or on the nearest lease day, if today is outside the lease).</summary>
    public static decimal CurrentMonthlyRent(Lease lease, DateOnly today)
    {
        var lastDay = Dates.Max(lease.StartDate, lease.EffectiveEndDate);
        return RentSchedule.MonthlyRateOn(lease.Terms, Dates.Clamp(today, lease.StartDate, lastDay));
    }

    public static LeaseDto ToDto(LeaseRow row, DateOnly today)
    {
        var lease = row.Lease;
        return new LeaseDto(
            lease.Id,
            lease.UnitId,
            row.UnitLabel,
            row.PropertyId,
            row.PropertyName,
            lease.RenterId,
            row.RenterName,
            lease.StartDate,
            lease.EndDate,
            lease.EffectiveEndDate,
            lease.MonthlyRent,
            CurrentMonthlyRent(lease, today),
            lease.PaymentDueDay,
            lease.AnnualEscalationPercent,
            lease.Status,
            lease.ActivatedOn,
            lease.TerminationDate,
            lease.TerminationReason,
            lease.ArrearsSince,
            lease.Notes,
            lease.CreatedAt,
            lease.UpdatedAt);
    }
}
