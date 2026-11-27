using LeaseLedger.Domain.Common;

namespace LeaseLedger.Domain.Leases;

public sealed record LeaseActivated(
    Guid LeaseId,
    Guid UnitId,
    Guid RenterId,
    DateOnly StartDate,
    DateOnly EndDate,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record LeaseTerminated(
    Guid LeaseId,
    DateOnly EffectiveDate,
    string Reason,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record LeaseEnded(
    Guid LeaseId,
    DateOnly EndDate,
    DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>Raised once, when a lease first has a charge past its due date. Raised again only after it has been cleared.</summary>
public sealed record LeaseWentIntoArrears(
    Guid LeaseId,
    decimal OverdueAmount,
    DateOnly OldestDueDate,
    int DaysOverdue,
    DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record LeaseArrearsCleared(
    Guid LeaseId,
    DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>Raised once per lease, when its end date comes within the configured notice window.</summary>
public sealed record LeaseNearingExpiry(
    Guid LeaseId,
    DateOnly EndDate,
    int DaysRemaining,
    DateTimeOffset OccurredAt) : IDomainEvent;
