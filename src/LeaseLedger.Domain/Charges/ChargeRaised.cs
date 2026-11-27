using LeaseLedger.Domain.Common;

namespace LeaseLedger.Domain.Charges;

public sealed record ChargeRaised(
    Guid ChargeId,
    Guid LeaseId,
    ChargeType Type,
    string Description,
    decimal Amount,
    DateOnly DueDate,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    DateTimeOffset OccurredAt) : IDomainEvent;
