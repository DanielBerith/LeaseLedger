using LeaseLedger.Domain.Leases;

namespace LeaseLedger.Application.Leases;

public sealed record LeaseRequest(
    Guid UnitId,
    Guid RenterId,
    DateOnly? StartDate,
    DateOnly? EndDate,
    decimal MonthlyRent,
    int PaymentDueDay,
    decimal AnnualEscalationPercent = 0m,
    string? Notes = null);

/// <param name="EffectiveDate">Last day rent is owed. Defaults to today (or the end date, if that has already passed).</param>
public sealed record TerminateLeaseRequest(string Reason, DateOnly? EffectiveDate = null);

public sealed record LeaseListQuery(
    LeaseStatus? Status = null,
    Guid? PropertyId = null,
    Guid? UnitId = null,
    Guid? RenterId = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 20);

public sealed record LeaseDto(
    Guid Id,
    Guid UnitId,
    string UnitLabel,
    Guid PropertyId,
    string PropertyName,
    Guid RenterId,
    string RenterName,
    DateOnly StartDate,
    DateOnly EndDate,
    DateOnly EffectiveEndDate,
    decimal MonthlyRent,
    decimal CurrentMonthlyRent,
    int PaymentDueDay,
    decimal AnnualEscalationPercent,
    LeaseStatus Status,
    DateOnly? ActivatedOn,
    DateOnly? TerminationDate,
    string? TerminationReason,
    DateOnly? ArrearsSince,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record RentScheduleDto(
    Guid LeaseId,
    DateOnly StartDate,
    DateOnly EndDate,
    DateOnly EffectiveEndDate,
    decimal MonthlyRent,
    decimal AnnualEscalationPercent,
    int PaymentDueDay,
    string Currency,
    decimal TotalRent,
    IReadOnlyList<RentRateDto> Rates,
    IReadOnlyList<RentScheduleMonthDto> Months);

public sealed record RentRateDto(int LeaseYear, DateOnly EffectiveFrom, decimal MonthlyRent);

public sealed record RentScheduleMonthDto(
    string Month,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    int DaysBilled,
    int DaysInMonth,
    bool IsProrated,
    bool IncludesEscalation,
    decimal Amount,
    DateOnly DueDate,
    IReadOnlyList<RentSegmentDto> Segments);

public sealed record RentSegmentDto(DateOnly From, DateOnly To, int Days, decimal MonthlyRate);
