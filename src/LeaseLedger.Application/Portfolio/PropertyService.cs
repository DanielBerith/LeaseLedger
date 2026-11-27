using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Common;
using LeaseLedger.Domain.Portfolio;
using Microsoft.EntityFrameworkCore;

namespace LeaseLedger.Application.Portfolio;

public sealed class PropertyService(ILeaseLedgerDbContext db, IBusinessClock clock)
{
    public async Task<PropertyDetailsDto> CreateAsync(PropertyRequest request, CancellationToken cancellationToken)
    {
        var property = Property.Create(
            request.Name,
            request.AddressLine1,
            request.AddressLine2,
            request.City,
            request.Region,
            request.PostalCode,
            clock.Now);

        db.Properties.Add(property);
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(property.Id, cancellationToken);
    }

    public async Task<PropertyDetailsDto> UpdateAsync(Guid id, PropertyRequest request, CancellationToken cancellationToken)
    {
        var property = await db.Properties.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new NotFoundException("Property", id);

        property.Update(
            request.Name,
            request.AddressLine1,
            request.AddressLine2,
            request.City,
            request.Region,
            request.PostalCode,
            clock.Now);

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<IReadOnlyList<PropertyDto>> ListAsync(CancellationToken cancellationToken)
    {
        var properties = await db.Properties.AsNoTracking().OrderBy(p => p.Name).ToListAsync(cancellationToken);
        var units = await UnitQueries.WithOccupancy(db, db.Units.AsNoTracking(), clock.Today).ToListAsync(cancellationToken);
        var unitsByProperty = units.ToLookup(u => u.Unit.PropertyId);

        return properties
            .Select(p => new PropertyDto(
                p.Id,
                p.Name,
                p.AddressLine1,
                p.AddressLine2,
                p.City,
                p.Region,
                p.PostalCode,
                unitsByProperty[p.Id].Count(),
                unitsByProperty[p.Id].Count(u => u.CurrentLeaseId is not null)))
            .ToList();
    }

    public async Task<PropertyDetailsDto> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var property = await db.Properties.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new NotFoundException("Property", id);

        var units = await UnitQueries
            .WithOccupancy(db, db.Units.AsNoTracking().Where(u => u.PropertyId == id).OrderBy(u => u.Label), clock.Today)
            .ToListAsync(cancellationToken);

        return new PropertyDetailsDto(
            property.Id,
            property.Name,
            property.AddressLine1,
            property.AddressLine2,
            property.City,
            property.Region,
            property.PostalCode,
            units.Select(UnitQueries.ToDto).ToList());
    }
}
