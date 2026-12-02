using System.Net;
using System.Text;
using LeaseLedger.Application.Common;
using LeaseLedger.Application.Leases;
using LeaseLedger.Application.Reporting;
using LeaseLedger.Domain.Leases;

namespace LeaseLedger.IntegrationTests;

public class LeaseApiTests
{
    [Fact]
    public async Task A_draft_lease_can_be_edited_freely()
    {
        using var factory = new LeaseLedgerApiFactory();
        var api = new ApiScenario(factory.CreateClient());
        var property = await api.PropertyAsync();
        var unit = await api.UnitAsync(property.Id);
        var otherUnit = await api.UnitAsync(property.Id);
        var renter = await api.RenterAsync();
        var draft = await api.DraftLeaseAsync(unit.Id, renter.Id, "2026-02-01", "2027-01-31");

        var updated = await api.Client.PutAndReadAsync<LeaseDto>($"/api/leases/{draft.Id}", new
        {
            unitId = otherUnit.Id,
            renterId = renter.Id,
            startDate = "2026-03-01",
            endDate = "2028-02-29",
            monthlyRent = 1100m,
            paymentDueDay = 5,
            annualEscalationPercent = 2m,
            notes = "Agreed after viewing",
        });

        Assert.Equal(LeaseStatus.Draft, updated.Status);
        Assert.Equal(otherUnit.Id, updated.UnitId);
        Assert.Equal(new DateOnly(2026, 3, 1), updated.StartDate);
        Assert.Equal(new DateOnly(2028, 2, 29), updated.EndDate);
        Assert.Equal(1100m, updated.MonthlyRent);
        Assert.Equal(1100m, updated.CurrentMonthlyRent);
        Assert.Equal(5, updated.PaymentDueDay);
        Assert.Equal("Agreed after viewing", updated.Notes);
    }

    [Fact]
    public async Task An_active_lease_only_accepts_changes_to_the_due_day_and_notes()
    {
        using var factory = new LeaseLedgerApiFactory();
        var api = new ApiScenario(factory.CreateClient());
        var rented = await api.RentedUnitAsync("2026-01-01", "2026-12-31", monthlyRent: 1000m);
        var lease = rented.Lease;
        object Terms(decimal rent, int dueDay, string? notes) => new
        {
            unitId = lease.UnitId,
            renterId = lease.RenterId,
            startDate = "2026-01-01",
            endDate = "2026-12-31",
            monthlyRent = rent,
            paymentDueDay = dueDay,
            annualEscalationPercent = 0m,
            notes,
        };

        Assert.Equal("Lease.TermsLocked",
            await api.Client.PutExpectingProblemAsync($"/api/leases/{lease.Id}", Terms(1200m, 1, null), HttpStatusCode.Conflict));

        var updated = await api.Client.PutAndReadAsync<LeaseDto>($"/api/leases/{lease.Id}", Terms(1000m, 10, "Pays by standing order"));

        Assert.Equal(10, updated.PaymentDueDay);
        Assert.Equal("Pays by standing order", updated.Notes);
        Assert.Equal(1000m, updated.MonthlyRent);
    }

    [Fact]
    public async Task Missing_dates_and_unknown_references_are_reported_per_field()
    {
        using var factory = new LeaseLedgerApiFactory();
        var api = new ApiScenario(factory.CreateClient());
        var property = await api.PropertyAsync();
        var unit = await api.UnitAsync(property.Id);
        var renter = await api.RenterAsync();

        using var missingStart = await api.Client.SendExpectingProblemDocumentAsync(HttpMethod.Post, "/api/leases",
            new { unitId = unit.Id, renterId = renter.Id, endDate = "2026-12-31", monthlyRent = 1000m, paymentDueDay = 1 }, HttpStatusCode.BadRequest);
        Assert.Equal("Request.Invalid", missingStart.RootElement.GetProperty("code").GetString());
        Assert.True(missingStart.RootElement.GetProperty("errors").TryGetProperty("startDate", out _));

        using var unknownUnit = await api.Client.SendExpectingProblemDocumentAsync(HttpMethod.Post, "/api/leases",
            new { unitId = Guid.NewGuid(), renterId = renter.Id, startDate = "2026-01-01", endDate = "2026-12-31", monthlyRent = 1000m, paymentDueDay = 1 },
            HttpStatusCode.BadRequest);
        Assert.True(unknownUnit.RootElement.GetProperty("errors").TryGetProperty("unitId", out _));

        using var unknownRenter = await api.Client.SendExpectingProblemDocumentAsync(HttpMethod.Post, "/api/leases",
            new { unitId = unit.Id, renterId = Guid.NewGuid(), startDate = "2026-01-01", endDate = "2026-12-31", monthlyRent = 1000m, paymentDueDay = 1 },
            HttpStatusCode.BadRequest);
        Assert.True(unknownRenter.RootElement.GetProperty("errors").TryGetProperty("renterId", out _));
    }

    [Fact]
    public async Task Leases_can_be_filtered_by_property_unit_renter_status_and_text()
    {
        using var factory = new LeaseLedgerApiFactory();
        var api = new ApiScenario(factory.CreateClient());
        var north = await api.PropertyAsync("North Block");
        var south = await api.PropertyAsync("South Block");
        var northA = await api.UnitAsync(north.Id, "A");
        var northB = await api.UnitAsync(north.Id, "B");
        var southA = await api.UnitAsync(south.Id, "A");
        var alpha = await api.RenterAsync("Test Renter Alpha");
        var beta = await api.RenterAsync("Test Renter Beta");
        var first = await api.ActiveLeaseAsync(northA.Id, alpha.Id, "2026-01-01", "2026-12-31");
        var second = await api.DraftLeaseAsync(northB.Id, alpha.Id, "2026-03-01", "2027-02-28");
        var third = await api.ActiveLeaseAsync(southA.Id, beta.Id, "2026-02-01", "2027-01-31");

        async Task<Guid[]> Ids(string query) =>
            (await api.Client.GetAndReadAsync<PagedResult<LeaseDto>>($"/api/leases{query}")).Items.Select(l => l.Id).ToArray();

        Assert.Equal(new[] { second.Id, first.Id }, await Ids($"?propertyId={north.Id}"));
        Assert.Equal(new[] { third.Id }, await Ids($"?unitId={southA.Id}"));
        Assert.Equal(new[] { second.Id, first.Id }, await Ids($"?renterId={alpha.Id}"));
        Assert.Equal(new[] { second.Id }, await Ids("?status=Draft"));
        Assert.Equal(new[] { third.Id, first.Id }, await Ids("?status=Active"));
        Assert.Equal(new[] { third.Id }, await Ids("?search=beta"));
        Assert.Equal(new[] { third.Id }, await Ids("?search=South"));
        Assert.Equal(new[] { second.Id, third.Id, first.Id }, await Ids(string.Empty));
    }

    [Fact]
    public async Task Lease_lists_are_paged()
    {
        using var factory = new LeaseLedgerApiFactory();
        var api = new ApiScenario(factory.CreateClient());
        var property = await api.PropertyAsync();
        var renter = await api.RenterAsync();
        for (var month = 1; month <= 5; month++)
        {
            var unit = await api.UnitAsync(property.Id);
            await api.DraftLeaseAsync(unit.Id, renter.Id, $"2026-{month:00}-01", "2027-12-31");
        }

        var firstPage = await api.Client.GetAndReadAsync<PagedResult<LeaseDto>>("/api/leases?page=1&pageSize=2");
        var lastPage = await api.Client.GetAndReadAsync<PagedResult<LeaseDto>>("/api/leases?page=3&pageSize=2");
        var beyond = await api.Client.GetAndReadAsync<PagedResult<LeaseDto>>("/api/leases?page=4&pageSize=2");

        Assert.Equal(5, firstPage.TotalCount);
        Assert.Equal(3, firstPage.TotalPages);
        Assert.Equal(new[] { new DateOnly(2026, 5, 1), new DateOnly(2026, 4, 1) }, firstPage.Items.Select(l => l.StartDate));
        Assert.Equal(new DateOnly(2026, 1, 1), Assert.Single(lastPage.Items).StartDate);
        Assert.Empty(beyond.Items);
        Assert.Equal(5, beyond.TotalCount);
    }

    [Theory]
    [InlineData("?page=0", "page")]
    [InlineData("?pageSize=0", "pageSize")]
    [InlineData("?pageSize=101", "pageSize")]
    public async Task Invalid_paging_is_rejected(string query, string field)
    {
        using var factory = new LeaseLedgerApiFactory();

        using var problem = await factory.CreateClient().SendExpectingProblemDocumentAsync(HttpMethod.Get, $"/api/leases{query}", null, HttpStatusCode.BadRequest);

        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    public async Task An_unknown_status_filter_is_a_bad_request()
    {
        using var factory = new LeaseLedgerApiFactory();

        using var response = await factory.CreateClient().GetAsync("/api/leases?status=Paused");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Expiring_leases_are_listed_soonest_first_within_the_window()
    {
        using var factory = new LeaseLedgerApiFactory(); // today is 2026-01-10
        var api = new ApiScenario(factory.CreateClient());
        var property = await api.PropertyAsync();
        var renter = await api.RenterAsync();
        async Task<LeaseDto> AddLease(string start, string end, bool activate = true)
        {
            var unit = await api.UnitAsync(property.Id);
            return activate
                ? await api.ActiveLeaseAsync(unit.Id, renter.Id, start, end)
                : await api.DraftLeaseAsync(unit.Id, renter.Id, start, end);
        }

        var endsSoon = await AddLease("2025-01-21", "2026-01-20");
        var endsNextMonth = await AddLease("2025-02-16", "2026-02-15");
        await AddLease("2025-07-01", "2026-06-30");
        await AddLease("2025-01-26", "2026-01-25", activate: false);

        var within40 = await api.Client.GetAndReadAsync<List<ExpiringLeaseDto>>("/api/leases/expiring?days=40");
        var defaultWindow = await api.Client.GetAndReadAsync<List<ExpiringLeaseDto>>("/api/leases/expiring");

        Assert.Equal(new[] { endsSoon.Id, endsNextMonth.Id }, within40.Select(l => l.LeaseId));
        Assert.Equal(new[] { 10, 36 }, within40.Select(l => l.DaysUntilExpiry));
        Assert.Equal(endsSoon.Id, Assert.Single(defaultWindow).LeaseId);
        Assert.Equal("days", await GetFirstErrorField(api.Client, "/api/leases/expiring?days=-1"));
    }

    [Fact]
    public async Task Every_lease_route_returns_404_for_an_unknown_lease()
    {
        using var factory = new LeaseLedgerApiFactory();
        var client = factory.CreateClient();
        var id = Guid.NewGuid();

        foreach (var route in new[] { "", "/rent-schedule", "/statement", "/audit", "/payments" })
        {
            Assert.Equal("Lease.NotFound", await client.GetExpectingProblemAsync($"/api/leases/{id}{route}", HttpStatusCode.NotFound));
        }

        Assert.Equal("Lease.NotFound", await client.PostExpectingProblemAsync($"/api/leases/{id}/activate", null, HttpStatusCode.NotFound));
        Assert.Equal("Lease.NotFound",
            await client.PostExpectingProblemAsync($"/api/leases/{id}/terminate", new { reason = "Test" }, HttpStatusCode.NotFound));
        Assert.Equal("Lease.NotFound",
            await client.PostExpectingProblemAsync($"/api/leases/{id}/payments", new { amount = 10m }, HttpStatusCode.NotFound));
    }

    [Fact]
    public async Task Malformed_json_is_a_bad_request()
    {
        using var factory = new LeaseLedgerApiFactory();
        using var body = new StringContent("{ not json", Encoding.UTF8, "application/json");

        using var response = await factory.CreateClient().PostAsync("/api/leases", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<string?> GetFirstErrorField(HttpClient client, string url)
    {
        using var problem = await client.SendExpectingProblemDocumentAsync(HttpMethod.Get, url, null, HttpStatusCode.BadRequest);
        return problem.RootElement.GetProperty("errors").EnumerateObject().First().Name;
    }
}
