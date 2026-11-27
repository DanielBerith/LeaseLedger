namespace LeaseLedger.Domain.Charges;

/// <summary>
/// What a charge is for. Only rent exists today; utilities, late fees, interest and deposits
/// slot in here later. Stored as text, so adding members needs no data migration.
/// </summary>
public enum ChargeType
{
    Rent,
}
