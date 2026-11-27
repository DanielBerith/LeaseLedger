using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Common;
using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Portfolio;
using Microsoft.EntityFrameworkCore;

namespace LeaseLedger.Application.Portfolio;

public sealed class UnitService(ILeaseLedgerDbContext db, IBusinessClock clock)
{
    public async Task<UnitDto> AddAsync(Guid propertyId, UnitRequest request, CancellationToken cancellationToken)
    {
        await EnsurePropertyExistsAsync(propertyId, cancellationToken);

        var unit = Unit.Create(propertyId, request.Label, request.Bedrooms, request.Notes, clock.Now);
        await EnsureLabelIsFreeAsync(unit, cancellationToken);

        db.Units.Add(unit);
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(unit.Id, cancellationToken);
    }

    public async Task<UnitDto> UpdateAsync(Guid unitId, UnitRequest request, CancellationToken cancellationToken)
    {
        var unit = await db.Units.FirstOrDefaultAsync(u => u.Id == unitId, cancellationToken)
            ?? throw new NotFoundException("Unit", unitId);

        unit.Update(request.Label, request.Bedrooms, request.Notes, clock.Now);
        await EnsureLabelIsFreeAsync(unit, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(unitId, cancellationToken);
    }

    public async Task<UnitDto> GetAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var row = await UnitQueries
            .WithOccupancy(db, db.Units.AsNoTracking().Where(u => u.Id == unitId), clock.Today)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Unit", unitId);

        return UnitQueries.ToDto(row);
    }

    public async Task<IReadOnlyList<UnitDto>> ListAsync(Guid propertyId, Occupancy? occupancy, CancellationToken cancellationToken)
    {
        await EnsurePropertyExistsAsync(propertyId, cancellationToken);

        var rows = await UnitQueries
            .WithOccupancy(db, db.Units.AsNoTracking().Where(u => u.PropertyId == propertyId).OrderBy(u => u.Label), clock.Today)
            .ToListAsync(cancellationToken);

        return rows
            .Select(UnitQueries.ToDto)
            .Where(u => occupancy is null || u.Occupancy == occupancy)
            .ToList();
    }

    private async Task EnsurePropertyExistsAsync(Guid propertyId, CancellationToken cancellationToken)
    {
        if (!await db.Properties.AnyAsync(p => p.Id == propertyId, cancellationToken))
        {
            throw new NotFoundException("Property", propertyId);
        }
    }

    private async Task EnsureLabelIsFreeAsync(Unit unit, CancellationToken cancellationToken)
    {
        var taken = await db.Units.AnyAsync(
            u => u.PropertyId == unit.PropertyId && u.Label == unit.Label && u.Id != unit.Id,
            cancellationToken);
        if (taken)
        {
            throw DomainException.Conflict("Unit.DuplicateLabel", $"The property already has a unit labelled '{unit.Label}'.");
        }
    }
}
