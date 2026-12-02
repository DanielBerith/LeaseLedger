using System.Net;
using LeaseLedger.Application.Portfolio;
using LeaseLedger.Application.Renters;
using LeaseLedger.Domain.Portfolio;
using LeaseLedger.Domain.Renters;

namespace LeaseLedger.IntegrationTests;

public class PropertyAndUnitApiTests
{
    [Fact]
    public async Task Properties_can_be_created_edited_and_listed_with_occupancy_counts()
    {
        using var factory = new LeaseLedgerApiFactory(); // today is 2026-01-10
        var api = new ApiScenario(factory.CreateClient());
        var property = await api.PropertyAsync("Test Property A");
        var vacant = await api.UnitAsync(property.Id, "1");
        var occupied = await api.UnitAsync(property.Id, "2");
        var renter = await api.RenterAsync();
        await api.ActiveLeaseAsync(occupied.Id, renter.Id, "2026-01-01", "2026-12-31");

        var updated = await api.Client.PutAndReadAsync<PropertyDetailsDto>($"/api/properties/{property.Id}", new
        {
            name = "Test Property B",
            addressLine1 = "2 Test Street",
            addressLine2 = "Building 1",
            city = "Test City",
            region = "Test Region",
            postalCode = "11111",
        });

        Assert.Equal("Test Property B", updated.Name);
        Assert.Equal("Building 1", updated.AddressLine2);
        Assert.Equal("Test Region", updated.Region);

        var listed = Assert.Single(await api.Client.GetAndReadAsync<List<PropertyDto>>("/api/properties"));
        Assert.Equal(2, listed.UnitCount);
        Assert.Equal(1, listed.OccupiedUnitCount);

        var details = await api.Client.GetAndReadAsync<PropertyDetailsDto>($"/api/properties/{property.Id}");
        Assert.Equal(new[] { "1", "2" }, details.Units.Select(u => u.Label));
        Assert.Equal(Occupancy.Vacant, details.Units.Single(u => u.Id == vacant.Id).Occupancy);
        var occupiedUnit = details.Units.Single(u => u.Id == occupied.Id);
        Assert.Equal(Occupancy.Occupied, occupiedUnit.Occupancy);
        Assert.NotNull(occupiedUnit.CurrentLeaseId);
    }

    [Fact]
    public async Task Units_can_be_filtered_by_occupancy()
    {
        using var factory = new LeaseLedgerApiFactory();
        var api = new ApiScenario(factory.CreateClient());
        var rented = await api.RentedUnitAsync("2026-01-01", "2026-12-31");
        var spare = await api.UnitAsync(rented.Property.Id, "Spare");

        var vacant = await api.Client.GetAndReadAsync<List<UnitDto>>($"/api/properties/{rented.Property.Id}/units?occupancy=Vacant");
        var occupied = await api.Client.GetAndReadAsync<List<UnitDto>>($"/api/properties/{rented.Property.Id}/units?occupancy=Occupied");
        var all = await api.Client.GetAndReadAsync<List<UnitDto>>($"/api/properties/{rented.Property.Id}/units");

        Assert.Equal(spare.Id, Assert.Single(vacant).Id);
        Assert.Equal(rented.Unit.Id, Assert.Single(occupied).Id);
        Assert.Equal(rented.Lease.Id, Assert.Single(occupied).CurrentLeaseId);
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task A_unit_is_vacant_before_its_lease_starts_and_after_it_ends()
    {
        using var factory = new LeaseLedgerApiFactory(); // today is 2026-01-10
        var api = new ApiScenario(factory.CreateClient());
        var rented = await api.RentedUnitAsync("2026-02-01", "2026-03-31");
        var unitUrl = $"/api/units/{rented.Unit.Id}";

        Assert.Equal(Occupancy.Vacant, (await api.Client.GetAndReadAsync<UnitDto>(unitUrl)).Occupancy);

        factory.SetToday(2026, 2, 1);
        Assert.Equal(Occupancy.Occupied, (await api.Client.GetAndReadAsync<UnitDto>(unitUrl)).Occupancy);

        factory.SetToday(2026, 4, 1);
        Assert.Equal(Occupancy.Vacant, (await api.Client.GetAndReadAsync<UnitDto>(unitUrl)).Occupancy);
    }

    [Fact]
    public async Task Unit_labels_are_unique_within_a_property_but_may_repeat_across_properties()
    {
        using var factory = new LeaseLedgerApiFactory();
        var api = new ApiScenario(factory.CreateClient());
        var first = await api.PropertyAsync();
        var second = await api.PropertyAsync();
        var unit101 = await api.UnitAsync(first.Id, "101");
        var unit102 = await api.UnitAsync(first.Id, "102");

        Assert.Equal("Unit.DuplicateLabel",
            await api.Client.PostExpectingProblemAsync($"/api/properties/{first.Id}/units", new { label = "101" }, HttpStatusCode.Conflict));
        Assert.Equal("Unit.DuplicateLabel",
            await api.Client.PutExpectingProblemAsync($"/api/units/{unit102.Id}", new { label = "101" }, HttpStatusCode.Conflict));

        var sameLabelElsewhere = await api.UnitAsync(second.Id, "101");
        Assert.Equal(second.Id, sameLabelElsewhere.PropertyId);
        Assert.NotEqual(unit101.Id, sameLabelElsewhere.Id);
    }

    [Fact]
    public async Task Editing_a_unit_changes_its_details()
    {
        using var factory = new LeaseLedgerApiFactory();
        var api = new ApiScenario(factory.CreateClient());
        var property = await api.PropertyAsync();
        var unit = await api.UnitAsync(property.Id, "1", bedrooms: 1);

        var updated = await api.Client.PutAndReadAsync<UnitDto>($"/api/units/{unit.Id}", new { label = "1A", bedrooms = 3, notes = "Corner unit" });

        Assert.Equal("1A", updated.Label);
        Assert.Equal(3, updated.Bedrooms);
        Assert.Equal("Corner unit", updated.Notes);
        Assert.Equal(updated, await api.Client.GetAndReadAsync<UnitDto>($"/api/units/{unit.Id}"));
    }

    [Fact]
    public async Task Unknown_properties_and_units_return_404()
    {
        using var factory = new LeaseLedgerApiFactory();
        var client = factory.CreateClient();
        var missing = Guid.NewGuid();

        Assert.Equal("Property.NotFound", await client.GetExpectingProblemAsync($"/api/properties/{missing}", HttpStatusCode.NotFound));
        Assert.Equal("Property.NotFound", await client.GetExpectingProblemAsync($"/api/properties/{missing}/units", HttpStatusCode.NotFound));
        Assert.Equal("Property.NotFound",
            await client.PostExpectingProblemAsync($"/api/properties/{missing}/units", new { label = "1" }, HttpStatusCode.NotFound));
        Assert.Equal("Unit.NotFound", await client.GetExpectingProblemAsync($"/api/units/{missing}", HttpStatusCode.NotFound));
        Assert.Equal("Unit.NotFound",
            await client.PutExpectingProblemAsync($"/api/units/{missing}", new { label = "1" }, HttpStatusCode.NotFound));
    }

    [Fact]
    public async Task Invalid_property_and_unit_input_is_rejected_with_a_code()
    {
        using var factory = new LeaseLedgerApiFactory();
        var api = new ApiScenario(factory.CreateClient());

        Assert.Equal("Property.Name", await api.Client.PostExpectingProblemAsync("/api/properties",
            new { name = " ", addressLine1 = "1 Test Street", city = "Test City", postalCode = "00000" }, HttpStatusCode.BadRequest));
        Assert.Equal("Property.City", await api.Client.PostExpectingProblemAsync("/api/properties",
            new { name = "Test Property", addressLine1 = "1 Test Street", postalCode = "00000" }, HttpStatusCode.BadRequest));

        var property = await api.PropertyAsync();
        Assert.Equal("Unit.Bedrooms", await api.Client.PostExpectingProblemAsync($"/api/properties/{property.Id}/units",
            new { label = "1", bedrooms = 60 }, HttpStatusCode.BadRequest));
    }
}

public class RenterApiTests
{
    [Fact]
    public async Task Renters_can_be_created_edited_fetched_and_searched()
    {
        using var factory = new LeaseLedgerApiFactory();
        var api = new ApiScenario(factory.CreateClient());
        var person = await api.RenterAsync("Test Renter One", email: "one@example.com");
        var company = await api.RenterAsync("Test Company Ltd", type: "Company");

        Assert.Equal(RenterType.Company, company.Type);
        Assert.Equal(person.Id, Assert.Single(await api.Client.GetAndReadAsync<List<RenterDto>>("/api/renters?search=one@")).Id);
        Assert.Equal(company.Id, Assert.Single(await api.Client.GetAndReadAsync<List<RenterDto>>("/api/renters?search=COMPANY")).Id);
        Assert.Equal(new[] { "Test Company Ltd", "Test Renter One" },
            (await api.Client.GetAndReadAsync<List<RenterDto>>("/api/renters")).Select(r => r.Name));

        var updated = await api.Client.PutAndReadAsync<RenterDto>($"/api/renters/{person.Id}",
            new { name = "Test Renter Uno", type = "Individual", email = "uno@example.com", phone = "+1 555 0100" });

        Assert.Equal("Test Renter Uno", updated.Name);
        Assert.Equal("+1 555 0100", updated.Phone);
        var fetched = await api.Client.GetAndReadAsync<RenterDto>($"/api/renters/{person.Id}");
        Assert.Equal("uno@example.com", fetched.Email);
        Assert.Equal(person.CreatedAt, fetched.CreatedAt);
    }

    [Fact]
    public async Task Search_wildcards_are_matched_literally()
    {
        using var factory = new LeaseLedgerApiFactory();
        var api = new ApiScenario(factory.CreateClient());
        await api.RenterAsync("Test Renter");
        await api.RenterAsync("Test 100% Renter");

        Assert.Equal("Test 100% Renter", Assert.Single(await api.Client.GetAndReadAsync<List<RenterDto>>("/api/renters?search=%25")).Name);
        Assert.Empty(await api.Client.GetAndReadAsync<List<RenterDto>>("/api/renters?search=_"));
    }

    [Fact]
    public async Task Invalid_or_unknown_renters_are_rejected()
    {
        using var factory = new LeaseLedgerApiFactory();
        var client = factory.CreateClient();

        Assert.Equal("Renter.Email",
            await client.PostExpectingProblemAsync("/api/renters", new { name = "Test Renter", email = "not-an-email" }, HttpStatusCode.BadRequest));
        Assert.Equal("Renter.Name",
            await client.PostExpectingProblemAsync("/api/renters", new { name = "", email = "renter@example.com" }, HttpStatusCode.BadRequest));
        Assert.Equal("Renter.NotFound", await client.GetExpectingProblemAsync($"/api/renters/{Guid.NewGuid()}", HttpStatusCode.NotFound));
    }
}
