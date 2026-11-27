namespace LeaseLedger.Domain.Portfolio;

/// <summary>
/// A unit is <see cref="Occupied"/> on a date when it has an active lease covering that date,
/// and <see cref="Vacant"/> otherwise.
/// </summary>
public enum Occupancy
{
    Vacant,
    Occupied,
}
