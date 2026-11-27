using LeaseLedger.Domain.Leases;

namespace LeaseLedger.Application.Reporting;

public enum StatementLineKind
{
    Charge,
    Payment,
}

/// <param name="Balance">Running balance after this line. Positive means the renter owes money; negative means credit.</param>
public sealed record StatementLineDto(
    DateOnly Date,
    StatementLineKind Kind,
    Guid ReferenceId,
    string Description,
    decimal? Charge,
    decimal? Payment,
    decimal Balance,
    DateOnly? DueDate,
    decimal? Outstanding,
    string? Note);

public sealed record StatementDto(
    Guid LeaseId,
    LeaseStatus LeaseStatus,
    string RenterName,
    string PropertyName,
    string UnitLabel,
    string Currency,
    DateOnly AsOf,
    decimal TotalCharged,
    decimal TotalPaid,
    decimal Balance,
    decimal CreditAvailable,
    decimal OverdueAmount,
    int DaysOverdue,
    IReadOnlyList<StatementLineDto> Lines);

public sealed record OverdueChargeDto(
    Guid ChargeId,
    string Description,
    DateOnly DueDate,
    int DaysOverdue,
    decimal Amount,
    decimal Outstanding);

public sealed record ArrearsItemDto(
    Guid LeaseId,
    LeaseStatus LeaseStatus,
    Guid RenterId,
    string RenterName,
    Guid PropertyId,
    string PropertyName,
    Guid UnitId,
    string UnitLabel,
    decimal OverdueAmount,
    int DaysOverdue,
    DateOnly OldestDueDate,
    decimal TotalOutstanding,
    IReadOnlyList<OverdueChargeDto> OverdueCharges);

public sealed record ArrearsReportDto(
    DateOnly AsOf,
    string Currency,
    decimal TotalOverdue,
    int LeaseCount,
    IReadOnlyList<ArrearsItemDto> Leases);

public sealed record ExpiringLeaseDto(
    Guid LeaseId,
    Guid RenterId,
    string RenterName,
    Guid PropertyId,
    string PropertyName,
    Guid UnitId,
    string UnitLabel,
    DateOnly StartDate,
    DateOnly EndDate,
    int DaysUntilExpiry,
    decimal CurrentMonthlyRent);
