namespace LeaseLedger.Domain.Leases;

/// <summary>
/// Allowed transitions: Draft → Active; Active → Terminated (early, with a reason);
/// Active → Ended (automatically, once the end date has passed). Ended and Terminated are final.
/// </summary>
public enum LeaseStatus
{
    Draft,
    Active,
    Ended,
    Terminated,
}
