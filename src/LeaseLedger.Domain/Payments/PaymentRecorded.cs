using LeaseLedger.Domain.Common;

namespace LeaseLedger.Domain.Payments;

public sealed record PaymentRecorded(
    Guid PaymentId,
    Guid LeaseId,
    decimal Amount,
    DateOnly ReceivedOn,
    PaymentMethod Method,
    DateTimeOffset OccurredAt) : IDomainEvent;
