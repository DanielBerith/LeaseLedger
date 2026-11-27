using LeaseLedger.Application.Abstractions;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Portfolio;

namespace LeaseLedger.Application.Portfolio;

internal sealed class UnitRow
{
    public required Unit Unit { get; init; }

    public Guid? CurrentLeaseId { get; init; }
}

internal static class UnitQueries
{
    /// <summary>Projects units with the active lease covering <paramref name="today"/>, which is what makes a unit Occupied.</summary>
    public static IQueryable<UnitRow> WithOccupancy(ILeaseLedgerDbContext db, IQueryable<Unit> units, DateOnly today)
    {
        var leases = db.Leases;
        return units.Select(unit => new UnitRow
        {
            Unit = unit,
            CurrentLeaseId = leases
                .Where(l => l.UnitId == unit.Id
                    && l.Status == LeaseStatus.Active
                    && l.StartDate <= today
                    && l.EndDate >= today)
                .Select(l => (Guid?)l.Id)
                .FirstOrDefault(),
        });
    }

    public static UnitDto ToDto(UnitRow row) => new(
        row.Unit.Id,
        row.Unit.PropertyId,
        row.Unit.Label,
        row.Unit.Bedrooms,
        row.Unit.Notes,
        row.CurrentLeaseId is null ? Occupancy.Vacant : Occupancy.Occupied,
        row.CurrentLeaseId);
}
