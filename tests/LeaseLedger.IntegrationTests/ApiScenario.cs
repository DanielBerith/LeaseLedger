using System.Net;
using LeaseLedger.Application.Billing;
using LeaseLedger.Application.Leases;
using LeaseLedger.Application.Payments;
using LeaseLedger.Application.Portfolio;
using LeaseLedger.Application.Renters;
using LeaseLedger.Application.Reporting;

namespace LeaseLedger.IntegrationTests;

/// <summary>Builds test data through the public API, so tests read as a sequence of business steps.</summary>
internal sealed class ApiScenario(HttpClient client)
{
    private int _sequence;

    public HttpClient Client => client;

    public Task<PropertyDetailsDto> PropertyAsync(string? name = null) =>
        client.PostAndReadAsync<PropertyDetailsDto>(
            "/api/properties",
            new { name = name ?? $"Test Property {Next()}", addressLine1 = "1 Test Street", city = "Test City", postalCode = "00000" },
            HttpStatusCode.Created);

    public Task<UnitDto> UnitAsync(Guid propertyId, string? label = null, int? bedrooms = null) =>
        client.PostAndReadAsync<UnitDto>(
            $"/api/properties/{propertyId}/units",
            new { label = label ?? $"U{Next()}", bedrooms },
            HttpStatusCode.Created);

    public Task<RenterDto> RenterAsync(string? name = null, string type = "Individual", string? email = null) =>
        client.PostAndReadAsync<RenterDto>(
            "/api/renters",
            new { name = name ?? $"Test Renter {Next()}", type, email },
            HttpStatusCode.Created);

    public Task<LeaseDto> DraftLeaseAsync(
        Guid unitId,
        Guid renterId,
        string startDate,
        string endDate,
        decimal monthlyRent = 1000m,
        int paymentDueDay = 1,
        decimal annualEscalationPercent = 0m) =>
        client.PostAndReadAsync<LeaseDto>(
            "/api/leases",
            new { unitId, renterId, startDate, endDate, monthlyRent, paymentDueDay, annualEscalationPercent },
            HttpStatusCode.Created);

    public async Task<LeaseDto> ActiveLeaseAsync(
        Guid unitId,
        Guid renterId,
        string startDate,
        string endDate,
        decimal monthlyRent = 1000m,
        int paymentDueDay = 1,
        decimal annualEscalationPercent = 0m)
    {
        var draft = await DraftLeaseAsync(unitId, renterId, startDate, endDate, monthlyRent, paymentDueDay, annualEscalationPercent);
        return await ActivateAsync(draft.Id);
    }

    /// <summary>A new property with one unit and one renter on an active lease.</summary>
    public async Task<RentedUnit> RentedUnitAsync(string startDate, string endDate, decimal monthlyRent = 1000m, string? renterName = null, int paymentDueDay = 1)
    {
        var property = await PropertyAsync();
        var unit = await UnitAsync(property.Id);
        var renter = await RenterAsync(renterName);
        var lease = await ActiveLeaseAsync(unit.Id, renter.Id, startDate, endDate, monthlyRent, paymentDueDay);
        return new RentedUnit(property, unit, renter, lease);
    }

    public Task<LeaseDto> ActivateAsync(Guid leaseId) =>
        client.PostAndReadAsync<LeaseDto>($"/api/leases/{leaseId}/activate", null, HttpStatusCode.OK);

    public Task<LeaseDto> TerminateAsync(Guid leaseId, string reason, string? effectiveDate = null) =>
        client.PostAndReadAsync<LeaseDto>($"/api/leases/{leaseId}/terminate", new { reason, effectiveDate }, HttpStatusCode.OK);

    public Task<PaymentDto> PayAsync(Guid leaseId, decimal amount, string? receivedOn = null) =>
        client.PostAndReadAsync<PaymentDto>($"/api/leases/{leaseId}/payments", new { amount, receivedOn }, HttpStatusCode.Created);

    public Task<StatementDto> StatementAsync(Guid leaseId) =>
        client.GetAndReadAsync<StatementDto>($"/api/leases/{leaseId}/statement");

    public Task<ArrearsReportDto> ArrearsAsync(string query = "") =>
        client.GetAndReadAsync<ArrearsReportDto>($"/api/arrears{query}");

    public async Task<BillingRunSummary> RunBillingAsync()
    {
        var summary = await client.PostAndReadAsync<BillingRunSummary>("/api/billing/run", null, HttpStatusCode.OK);
        Assert.Equal(0, summary.Failures);
        return summary;
    }

    private int Next() => ++_sequence;
}

internal sealed record RentedUnit(PropertyDetailsDto Property, UnitDto Unit, RenterDto Renter, LeaseDto Lease);
