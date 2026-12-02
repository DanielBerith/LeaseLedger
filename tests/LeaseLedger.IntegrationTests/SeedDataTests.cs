using LeaseLedger.Application.Audit;
using LeaseLedger.Application.Common;
using LeaseLedger.Application.Leases;
using LeaseLedger.Application.Portfolio;
using LeaseLedger.Application.Renters;
using LeaseLedger.Application.Reporting;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Infrastructure.Persistence;

namespace LeaseLedger.IntegrationTests;

public class SeedDataTests
{
    [Fact]
    public async Task The_demo_seed_covers_every_case_asked_for_and_only_runs_once()
    {
        using var factory = new LeaseLedgerApiFactory(new Dictionary<string, string?> { ["Seed:Enabled"] = "true" }); // today is 2026-01-10
        var api = new ApiScenario(factory.CreateClient());

        // Two properties with a few units, some occupied.
        var properties = await api.Client.GetAndReadAsync<List<PropertyDto>>("/api/properties");
        Assert.Equal(new[] { (4, 3), (3, 1) }, properties.Select(p => (p.UnitCount, p.OccupiedUnitCount)));
        Assert.Equal(6, (await api.Client.GetAndReadAsync<List<RenterDto>>("/api/renters")).Count);

        var leases = (await api.Client.GetAndReadAsync<PagedResult<LeaseDto>>("/api/leases?pageSize=20")).Items;
        Assert.Equal(6, leases.Count);
        Assert.Equal(4, leases.Count(l => l.Status == LeaseStatus.Active));
        Assert.Single(leases, l => l.Status == LeaseStatus.Ended);
        Assert.Single(leases, l => l.Status == LeaseStatus.Draft);

        // In arrears: 750.00 left on one month plus two unpaid months of 1350.00.
        var inArrears = Assert.Single((await api.ArrearsAsync()).Leases);
        Assert.Equal("Demo Renter C", inArrears.RenterName);
        Assert.Equal(3450m, inArrears.OverdueAmount);
        Assert.Equal(3, inArrears.OverdueCharges.Count);

        // About to expire.
        var expiring = Assert.Single(await api.Client.GetAndReadAsync<List<ExpiringLeaseDto>>("/api/leases/expiring?days=30"));
        Assert.Equal("Demo Company Ltd", expiring.RenterName);
        Assert.Equal(21, expiring.DaysUntilExpiry);

        // Past an anniversary (escalated twice), with 100.00 credit.
        var pastAnniversary = leases.Single(l => l.RenterName == "Demo Renter A");
        Assert.Equal(1500m, pastAnniversary.MonthlyRent);
        Assert.Equal(1591.35m, pastAnniversary.CurrentMonthlyRent);
        Assert.Equal(100m, (await api.StatementAsync(pastAnniversary.Id)).CreditAvailable);

        // Mid-month start, so the first month is prorated.
        var midMonth = leases.Single(l => l.RenterName == "Demo Renter B");
        Assert.Equal(15, midMonth.StartDate.Day);
        var firstLine = (await api.StatementAsync(midMonth.Id)).Lines[0];
        Assert.Equal(StatementLineKind.Charge, firstLine.Kind);
        Assert.Contains("prorated", firstLine.Description);

        // The audit trail shows the data came from the seed.
        var audit = await api.Client.GetAndReadAsync<List<AuditEntryDto>>($"/api/leases/{midMonth.Id}/audit");
        Assert.NotEmpty(audit);
        Assert.All(audit, entry => Assert.Equal("system:seed", entry.Actor));

        // Starting again does not seed a second time.
        await factory.Services.InitializeDatabaseAsync();
        Assert.Equal(2, (await api.Client.GetAndReadAsync<List<PropertyDto>>("/api/properties")).Count);
    }

    [Fact]
    public async Task Nothing_is_seeded_when_seeding_is_switched_off()
    {
        using var factory = new LeaseLedgerApiFactory();

        Assert.Empty(await factory.CreateClient().GetAndReadAsync<List<PropertyDto>>("/api/properties"));
    }
}
