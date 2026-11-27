using LeaseLedger.Domain.Payments;

namespace LeaseLedger.Application.Payments;

/// <param name="ReceivedOn">Defaults to today.</param>
public sealed record RecordPaymentRequest(
    decimal Amount,
    DateOnly? ReceivedOn = null,
    PaymentMethod Method = PaymentMethod.BankTransfer,
    string? Reference = null,
    string? Notes = null);

public sealed record PaymentDto(
    Guid Id,
    Guid LeaseId,
    decimal Amount,
    DateOnly ReceivedOn,
    PaymentMethod Method,
    string? Reference,
    string? Notes,
    decimal AppliedAmount,
    decimal UnappliedAmount,
    DateTimeOffset RecordedAt,
    IReadOnlyList<PaymentAllocationDto> Allocations);

public sealed record PaymentAllocationDto(
    Guid ChargeId,
    string ChargeDescription,
    DateOnly ChargeDueDate,
    decimal Amount,
    DateTimeOffset AllocatedAt);
