using LeaseLedger.Domain.Common;

namespace LeaseLedger.Domain.Portfolio;

/// <summary>
/// A rentable space inside a property. Whether it is vacant or occupied is not stored:
/// it is worked out from its leases (see <see cref="Occupancy"/>).
/// </summary>
public sealed class Unit : Entity
{
    public const int MaxLabelLength = 50;
    public const int MaxNotesLength = 1000;

    private Unit()
    {
    }

    public Guid PropertyId { get; private set; }

    public string Label { get; private set; } = string.Empty;

    public int? Bedrooms { get; private set; }

    public string? Notes { get; private set; }

    /// <summary>
    /// Goes up by one each time a lease on this unit is activated. Because every update is checked
    /// against the unit's concurrency token, two activations racing each other on the same unit
    /// cannot both succeed, so the "no overlapping active leases" rule holds under concurrency.
    /// </summary>
    public int OccupancyRevision { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Unit Create(Guid propertyId, string label, int? bedrooms, string? notes, DateTimeOffset now)
    {
        if (propertyId == Guid.Empty)
        {
            throw DomainException.Validation("Unit.Property", "A unit must belong to a property.");
        }

        var unit = new Unit { Id = Guid.NewGuid(), PropertyId = propertyId, CreatedAt = now };
        unit.Update(label, bedrooms, notes, now);
        return unit;
    }

    public void Update(string label, int? bedrooms, string? notes, DateTimeOffset now)
    {
        if (bedrooms is < 0 or > 50)
        {
            throw DomainException.Validation("Unit.Bedrooms", "Bedrooms must be between 0 and 50.");
        }

        Label = Guard.Required(label, "Unit.Label", "Label", MaxLabelLength);
        Bedrooms = bedrooms;
        Notes = Guard.Optional(notes, "Unit.Notes", "Notes", MaxNotesLength);
        UpdatedAt = now;
    }

    public void RecordLeaseActivation(DateTimeOffset now)
    {
        OccupancyRevision++;
        UpdatedAt = now;
    }
}
