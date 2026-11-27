namespace LeaseLedger.Domain.Leases;

/// <summary>
/// The financial terms the rent schedule is computed from.
/// <paramref name="EndDate"/> is the last day rent is owed (inclusive): the contract end date,
/// or the termination date if the lease was terminated early.
/// </summary>
public sealed record LeaseTerms(
    DateOnly StartDate,
    DateOnly EndDate,
    decimal MonthlyRent,
    decimal AnnualEscalationPercent,
    int PaymentDueDay);
