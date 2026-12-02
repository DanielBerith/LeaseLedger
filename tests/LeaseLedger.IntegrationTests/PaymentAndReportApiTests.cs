using System.Net;
using System.Net.Http.Json;
using LeaseLedger.Application.Payments;
using LeaseLedger.Application.Reporting;
using LeaseLedger.Domain.Payments;

namespace LeaseLedger.IntegrationTests;

public class PaymentApiTests
{
    [Fact]
    public async Task A_recorded_payment_can_be_fetched_from_its_location_and_listed()
    {
        using var factory = new LeaseLedgerApiFactory(); // today is 2026-01-10
        var api = new ApiScenario(factory.CreateClient());
        var lease = (await api.RentedUnitAsync("2026-01-01", "2026-12-31")).Lease;

        using var response = await api.Client.PostAsJsonAsync($"/api/leases/{lease.Id}/payments",
            new { amount = 400m, reference = "TX-1" }, LeaseLedgerApiFactory.Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<PaymentDto>(LeaseLedgerApiFactory.Json);
        var location = response.Headers.Location?.OriginalString;

        Assert.NotNull(created);
        Assert.NotNull(location);
        Assert.Equal($"/api/leases/{lease.Id}/payments/{created.Id}", location);

        var fetched = await api.Client.GetAndReadAsync<PaymentDto>(location);
        Assert.Equal(created.Id, fetched.Id);
        Assert.Equal(400m, fetched.Amount);
        Assert.Equal(new DateOnly(2026, 1, 10), fetched.ReceivedOn);
        Assert.Equal(PaymentMethod.BankTransfer, fetched.Method);
        Assert.Equal("TX-1", fetched.Reference);
        var allocation = Assert.Single(fetched.Allocations);
        Assert.Equal("Rent January 2026", allocation.ChargeDescription);
        Assert.Equal(400m, allocation.Amount);

        var listed = await api.Client.GetAndReadAsync<List<PaymentDto>>($"/api/leases/{lease.Id}/payments");
        Assert.Equal(created.Id, Assert.Single(listed).Id);
    }

    [Fact]
    public async Task Invalid_payments_are_rejected()
    {
        using var factory = new LeaseLedgerApiFactory();
        var api = new ApiScenario(factory.CreateClient());
        var rented = await api.RentedUnitAsync("2026-01-01", "2026-12-31");
        var draft = await api.DraftLeaseAsync(rented.Unit.Id, rented.Renter.Id, "2027-01-01", "2027-12-31");
        var payments = $"/api/leases/{rented.Lease.Id}/payments";

        Assert.Equal("Payment.LeaseNotActivated",
            await api.Client.PostExpectingProblemAsync($"/api/leases/{draft.Id}/payments", new { amount = 100m }, HttpStatusCode.Conflict));
        Assert.Equal("Payment.ReceivedInFuture",
            await api.Client.PostExpectingProblemAsync(payments, new { amount = 100m, receivedOn = "2026-01-11" }, HttpStatusCode.BadRequest));
        Assert.Equal("Payment.Amount",
            await api.Client.PostExpectingProblemAsync(payments, new { amount = 0m }, HttpStatusCode.BadRequest));
        Assert.Equal("Payment.NotFound",
            await api.Client.GetExpectingProblemAsync($"{payments}/{Guid.NewGuid()}", HttpStatusCode.NotFound));

        using var unknownMethod = await api.Client.PostAsJsonAsync(payments, new { amount = 100m, method = "Barter" }, LeaseLedgerApiFactory.Json);
        Assert.Equal(HttpStatusCode.BadRequest, unknownMethod.StatusCode);
        Assert.Empty(await api.Client.GetAndReadAsync<List<PaymentDto>>(payments));
    }

    [Fact]
    public async Task A_payment_is_only_found_under_its_own_lease()
    {
        using var factory = new LeaseLedgerApiFactory();
        var api = new ApiScenario(factory.CreateClient());
        var first = await api.RentedUnitAsync("2026-01-01", "2026-12-31");
        var second = await api.RentedUnitAsync("2026-01-01", "2026-12-31");
        var payment = await api.PayAsync(first.Lease.Id, 250m);

        Assert.Equal("Payment.NotFound",
            await api.Client.GetExpectingProblemAsync($"/api/leases/{second.Lease.Id}/payments/{payment.Id}", HttpStatusCode.NotFound));
    }

    [Fact]
    public async Task Paying_a_terminated_lease_settles_what_is_still_owed()
    {
        using var factory = new LeaseLedgerApiFactory(); // today is 2026-01-10
        var api = new ApiScenario(factory.CreateClient());
        var lease = (await api.RentedUnitAsync("2026-01-01", "2026-12-31")).Lease;
        factory.SetToday(2026, 3, 10);
        Assert.Equal(2, (await api.RunBillingAsync()).ChargesRaised);

        await api.TerminateAsync(lease.Id, "Renter relocating");

        // March is cut to 10 of 31 days: 1000 × 10 / 31 = 322.58
        var owed = Assert.Single((await api.ArrearsAsync()).Leases);
        Assert.Equal(2322.58m, owed.OverdueAmount);
        var march = (await api.StatementAsync(lease.Id)).Lines.Single(l => l.Description.StartsWith("Rent March 2026"));
        Assert.Equal(322.58m, march.Charge);
        Assert.Contains("terminated effective 2026-03-10", march.Note);

        await api.PayAsync(lease.Id, 2322.58m);

        Assert.Empty((await api.ArrearsAsync()).Leases);
        Assert.Equal(0m, (await api.StatementAsync(lease.Id)).Balance);
    }
}

public class ReportApiTests
{
    [Fact]
    public async Task Arrears_can_be_filtered_by_property_and_days_overdue()
    {
        using var factory = new LeaseLedgerApiFactory(); // today is 2026-01-10
        var api = new ApiScenario(factory.CreateClient());
        var nineDays = await api.RentedUnitAsync("2026-01-01", "2026-12-31");
        var fiveDays = await api.RentedUnitAsync("2026-01-05", "2026-12-31"); // 27/31 of 1000 = 870.97, due 5 January

        var all = await api.ArrearsAsync();
        Assert.Equal(2, all.LeaseCount);
        Assert.Equal(1870.97m, all.TotalOverdue);
        Assert.Equal("USD", all.Currency);
        Assert.Equal(new[] { nineDays.Lease.Id, fiveDays.Lease.Id }, all.Leases.Select(l => l.LeaseId));
        Assert.Equal(new[] { 9, 5 }, all.Leases.Select(l => l.DaysOverdue));
        var first = all.Leases[0];
        Assert.Equal(1000m, first.TotalOutstanding);
        Assert.Equal(nineDays.Property.Name, first.PropertyName);
        Assert.Equal(new DateOnly(2026, 1, 1), Assert.Single(first.OverdueCharges).DueDate);

        Assert.Equal(fiveDays.Lease.Id, Assert.Single((await api.ArrearsAsync($"?propertyId={fiveDays.Property.Id}")).Leases).LeaseId);
        Assert.Equal(nineDays.Lease.Id, Assert.Single((await api.ArrearsAsync("?minDaysOverdue=6")).Leases).LeaseId);
        Assert.Equal("Request.Invalid", await api.Client.GetExpectingProblemAsync("/api/arrears?minDaysOverdue=-1", HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Rent_not_yet_due_is_owed_but_not_overdue()
    {
        using var factory = new LeaseLedgerApiFactory(); // today is 2026-01-10
        var api = new ApiScenario(factory.CreateClient());
        var lease = (await api.RentedUnitAsync("2026-01-01", "2026-12-31", paymentDueDay: 15)).Lease;

        var statement = await api.StatementAsync(lease.Id);
        Assert.Equal(1000m, statement.Balance);
        Assert.Equal(0m, statement.OverdueAmount);
        Assert.Equal(0, statement.DaysOverdue);
        Assert.Empty((await api.ArrearsAsync()).Leases);

        factory.SetToday(2026, 1, 16);
        Assert.Equal(1, Assert.Single((await api.ArrearsAsync()).Leases).DaysOverdue);
    }

    [Fact]
    public async Task The_statement_lists_charges_before_payments_on_the_same_day_with_a_running_balance()
    {
        using var factory = new LeaseLedgerApiFactory(); // today is 2026-01-10
        var api = new ApiScenario(factory.CreateClient());
        var lease = (await api.RentedUnitAsync("2026-01-01", "2026-12-31")).Lease;
        await api.PayAsync(lease.Id, 300m, receivedOn: "2026-01-01");
        await api.PayAsync(lease.Id, 900m);

        var statement = await api.StatementAsync(lease.Id);

        Assert.Equal(new[] { StatementLineKind.Charge, StatementLineKind.Payment, StatementLineKind.Payment }, statement.Lines.Select(l => l.Kind));
        Assert.Equal(new[] { 1000m, 700m, -200m }, statement.Lines.Select(l => l.Balance));
        Assert.Equal(1000m, statement.TotalCharged);
        Assert.Equal(1200m, statement.TotalPaid);
        Assert.Equal(-200m, statement.Balance);
        Assert.Equal(200m, statement.CreditAvailable);
        Assert.Equal(0m, statement.OverdueAmount);
        Assert.Equal(new DateOnly(2026, 1, 10), statement.AsOf);
        Assert.Equal(0m, statement.Lines[0].Outstanding);
    }
}
