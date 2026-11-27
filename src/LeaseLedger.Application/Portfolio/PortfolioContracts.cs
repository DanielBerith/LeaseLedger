using LeaseLedger.Domain.Portfolio;

namespace LeaseLedger.Application.Portfolio;

public sealed record PropertyRequest(
    string Name,
    string AddressLine1,
    string City,
    string PostalCode,
    string? AddressLine2 = null,
    string? Region = null);

public sealed record PropertyDto(
    Guid Id,
    string Name,
    string AddressLine1,
    string? AddressLine2,
    string City,
    string? Region,
    string PostalCode,
    int UnitCount,
    int OccupiedUnitCount);

public sealed record PropertyDetailsDto(
    Guid Id,
    string Name,
    string AddressLine1,
    string? AddressLine2,
    string City,
    string? Region,
    string PostalCode,
    IReadOnlyList<UnitDto> Units);

public sealed record UnitRequest(string Label, int? Bedrooms = null, string? Notes = null);

public sealed record UnitDto(
    Guid Id,
    Guid PropertyId,
    string Label,
    int? Bedrooms,
    string? Notes,
    Occupancy Occupancy,
    Guid? CurrentLeaseId);
