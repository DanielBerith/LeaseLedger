using LeaseLedger.Domain.Renters;

namespace LeaseLedger.Application.Renters;

public sealed record RenterRequest(
    string Name,
    RenterType Type = RenterType.Individual,
    string? Email = null,
    string? Phone = null);

public sealed record RenterDto(
    Guid Id,
    RenterType Type,
    string Name,
    string? Email,
    string? Phone,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
