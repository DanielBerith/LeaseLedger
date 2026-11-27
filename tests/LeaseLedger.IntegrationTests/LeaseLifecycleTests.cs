using System.Net;
using LeaseLedger.Application.Audit;
using LeaseLedger.Application.Billing;
using LeaseLedger.Application.Common;
using LeaseLedger.Application.Leases;
using LeaseLedger.Application.Payments;
using LeaseLedger.Application.Portfolio;
using LeaseLedger.Application.Renters;
using LeaseLedger.Application.Reporting;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Portfolio;

namespace LeaseLedger.IntegrationTests;

public class LeaseLifecycleTests
{
    [Fact]
    public async Task A_lease_is_charged_monthly_paid_and_tracked_through_the_api()
    {
        using var factory = new LeaseLedgerApiFactory(); // today is 2026-01-10
        var client = factory.CreateClient();

        var property = await client.PostAndReadAsync<PropertyDetailsDto>("/api/properties",
            new { name = "Test Property 1", addressLine1 = "1 Test Street", city = "Test City", postalCode = "00000" }, HttpStatusCode.Created);
        var unit = await client.PostAndReadAsync<UnitDto>($"/api/properties/{property.Id}/units",
            new { label = "1A", bedrooms = 2 }, HttpStatusCode.Created);
        var renter = await client.PostAndReadAsync<RenterDto>("/api/renters",
            new { name = "Test Renter 1", email = "renter1@example.com" }, HttpStatusCode.Created);
        Assert.Equal(Occupancy.Vacant, unit.Occupancy);

        // Two-year lease starting mid-month, 1200.00 a month, due on the 1st, 3% annual escalation.
        var lease = await client.PostAndReadAsync<LeaseDto>("/api/leases", new
        {
            unitId = unit.Id,
            renterId = renter.Id,
            startDate = "2026-01-15",
            endDate = "2028-01-14",
            monthlyRent = 1200m,
            paymentDueDay = 1,
            annualEscalationPercent = 3m,
        }, HttpStatusCode.Created);
        Assert.Equal(LeaseStatus.Draft, lease.Status);

        // Activating charges January straight away, prorated 17/31 and due on the start date.
        lease = await client.PostAndReadAsync<LeaseDto>($"/api/leases/{lease.Id}/activate", null, HttpStatusCode.OK);
        Assert.Equal(LeaseStatus.Active, lease.Status);
        var statement = await client.GetAndReadAsync<StatementDto>($"/api/leases/{lease.Id}/statement");
        var january = Assert.Single(statement.Lines);
        Assert.Equal(658.06m, january.Charge);
        Assert.Equal(new DateOnly(2026, 1, 15), january.DueDate);

        // Invalid transition.
        Assert.Equal("Lease.InvalidTransition",
            await client.PostExpectingProblemAsync($"/api/leases/{lease.Id}/activate", null, HttpStatusCode.Conflict));

        // The unit is occupied once the lease has started.
        factory.SetToday(2026, 1, 20);
        Assert.Equal(Occupancy.Occupied, (await client.GetAndReadAsync<UnitDto>($"/api/units/{unit.Id}")).Occupancy);

        // Daily billing: one charge per month, however often it runs.
        factory.SetToday(2026, 2, 3);
        Assert.Equal(1, (await RunBilling(client)).ChargesRaised);
        Assert.Equal(0, (await RunBilling(client)).ChargesRaised);
        factory.SetToday(2026, 3, 10);
        Assert.Equal(1, (await RunBilling(client)).ChargesRaised);
        Assert.Equal(0, (await RunBilling(client)).ChargesRaised);

        statement = await client.GetAndReadAsync<StatementDto>($"/api/leases/{lease.Id}/statement");
        Assert.Equal(new decimal?[] { 658.06m, 1200m, 1200m }, statement.Lines.Select(l => l.Charge));
        Assert.Equal(3058.06m, statement.Balance);

        // A part-payment is allocated oldest charge first and leaves March partly unpaid.
        var payment = await client.PostAndReadAsync<PaymentDto>($"/api/leases/{lease.Id}/payments",
            new { amount = 3000m, method = "BankTransfer", reference = "TX-1" }, HttpStatusCode.Created);
        Assert.Equal(new[] { 658.06m, 1200m, 1141.94m }, payment.Allocations.Select(a => a.Amount));
        Assert.Equal(0m, payment.UnappliedAmount);

        var arrears = await client.GetAndReadAsync<ArrearsReportDto>("/api/arrears");
        var inArrears = Assert.Single(arrears.Leases);
        Assert.Equal(lease.Id, inArrears.LeaseId);
        Assert.Equal(58.06m, inArrears.OverdueAmount);
        Assert.Equal(9, inArrears.DaysOverdue);
        Assert.Equal(new DateOnly(2026, 3, 1), inArrears.OldestDueDate);

        // An overpayment clears the arrears and leaves credit...
        payment = await client.PostAndReadAsync<PaymentDto>($"/api/leases/{lease.Id}/payments",
            new { amount = 100m }, HttpStatusCode.Created);
        Assert.Equal(41.94m, payment.UnappliedAmount);
        Assert.Empty((await client.GetAndReadAsync<ArrearsReportDto>("/api/arrears")).Leases);

        // ...which goes against the next charge when it is raised.
        factory.SetToday(2026, 4, 2);
        Assert.Equal(1, (await RunBilling(client)).ChargesRaised);
        statement = await client.GetAndReadAsync<StatementDto>($"/api/leases/{lease.Id}/statement");
        var april = statement.Lines.Single(l => l.Description.StartsWith("Rent April 2026"));
        Assert.Equal(1158.06m, april.Outstanding);
        Assert.Equal(1158.06m, statement.Balance);
        Assert.Equal(0m, statement.CreditAvailable);

        // Rent schedule: escalation from the anniversary (15 January 2027) and prorated first and last months.
        var schedule = await client.GetAndReadAsync<RentScheduleDto>($"/api/leases/{lease.Id}/rent-schedule");
        Assert.Equal(25, schedule.Months.Count);
        Assert.Equal(new[] { 1200m, 1236m }, schedule.Rates.Select(r => r.MonthlyRent));
        var january2027 = schedule.Months.Single(m => m.Month == "2027-01");
        Assert.True(january2027.IncludesEscalation);
        Assert.Equal(1219.74m, january2027.Amount); // (14 × 1200 + 17 × 1236) / 31
        Assert.Equal(1236m, schedule.Months.Single(m => m.Month == "2027-02").Amount);
        Assert.Equal(558.19m, schedule.Months.Single(m => m.Month == "2028-01").Amount); // 1236 × 14 / 31

        // Listing with filter and paging.
        var page = await client.GetAndReadAsync<PagedResult<LeaseDto>>("/api/leases?status=Active&page=1&pageSize=10");
        Assert.Equal(1, page.TotalCount);
        Assert.Equal(lease.Id, Assert.Single(page.Items).Id);

        // Every change to the lease and every payment is in the audit trail.
        var audit = await client.GetAndReadAsync<List<AuditEntryDto>>($"/api/leases/{lease.Id}/audit");
        Assert.Contains(audit, a => a.EntityType == "Lease" && a.Action == "Created");
        Assert.Contains(audit, a => a.EntityType == "Lease" && a.Action == "Activated");
        Assert.Equal(4, audit.Count(a => a.EntityType == "Charge" && a.Action == "Raised"));
        Assert.Equal(2, audit.Count(a => a.EntityType == "Payment" && a.Action == "Recorded"));
        Assert.All(audit, a => Assert.Equal(ActorContext.Api, a.Actor));
    }

    [Fact]
    public async Task An_overlapping_lease_cannot_be_activated_until_the_unit_is_free()
    {
        using var factory = new LeaseLedgerApiFactory(); // today is 2026-01-10
        var client = factory.CreateClient();

        var property = await client.PostAndReadAsync<PropertyDetailsDto>("/api/properties",
            new { name = "Test Property 2", addressLine1 = "2 Test Street", city = "Test City", postalCode = "00000" }, HttpStatusCode.Created);
        var unit = await client.PostAndReadAsync<UnitDto>($"/api/properties/{property.Id}/units", new { label = "B" }, HttpStatusCode.Created);
        var first = await client.PostAndReadAsync<RenterDto>("/api/renters", new { name = "Test Renter 2" }, HttpStatusCode.Created);
        var second = await client.PostAndReadAsync<RenterDto>("/api/renters", new { name = "Test Company Ltd", type = "Company" }, HttpStatusCode.Created);

        var current = await client.PostAndReadAsync<LeaseDto>("/api/leases",
            new { unitId = unit.Id, renterId = first.Id, startDate = "2026-01-01", endDate = "2026-12-31", monthlyRent = 950m, paymentDueDay = 1 },
            HttpStatusCode.Created);
        await client.PostAndReadAsync<LeaseDto>($"/api/leases/{current.Id}/activate", null, HttpStatusCode.OK);

        var next = await client.PostAndReadAsync<LeaseDto>("/api/leases",
            new { unitId = unit.Id, renterId = second.Id, startDate = "2026-07-01", endDate = "2027-06-30", monthlyRent = 1000m, paymentDueDay = 1 },
            HttpStatusCode.Created);
        Assert.Equal("Lease.Overlap",
            await client.PostExpectingProblemAsync($"/api/leases/{next.Id}/activate", null, HttpStatusCode.Conflict));

        // A termination date in the future is rejected; terminating on the last day frees the unit.
        Assert.Equal("Lease.TerminationInFuture",
            await client.PostExpectingProblemAsync($"/api/leases/{current.Id}/terminate",
                new { reason = "Renter moving out", effectiveDate = "2026-06-30" }, HttpStatusCode.BadRequest));

        factory.SetToday(2026, 6, 30);
        var terminated = await client.PostAndReadAsync<LeaseDto>($"/api/leases/{current.Id}/terminate",
            new { reason = "Renter moving out" }, HttpStatusCode.OK);
        Assert.Equal(LeaseStatus.Terminated, terminated.Status);
        Assert.Equal(new DateOnly(2026, 6, 30), terminated.EffectiveEndDate);

        var activated = await client.PostAndReadAsync<LeaseDto>($"/api/leases/{next.Id}/activate", null, HttpStatusCode.OK);
        Assert.Equal(LeaseStatus.Active, activated.Status);

        Assert.Equal("Lease.InvalidTransition",
            await client.PostExpectingProblemAsync($"/api/leases/{current.Id}/terminate", new { reason = "Again" }, HttpStatusCode.Conflict));
        Assert.Equal("Payment.Amount",
            await client.PostExpectingProblemAsync($"/api/leases/{next.Id}/payments", new { amount = 10.005m }, HttpStatusCode.BadRequest));
    }

    private static async Task<BillingRunSummary> RunBilling(HttpClient client)
    {
        var summary = await client.PostAndReadAsync<BillingRunSummary>("/api/billing/run", null, HttpStatusCode.OK);
        Assert.Equal(0, summary.Failures);
        return summary;
    }
}
