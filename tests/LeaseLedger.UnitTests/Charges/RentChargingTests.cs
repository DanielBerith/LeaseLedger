using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Ledger;
using LeaseLedger.Domain.Payments;
using static LeaseLedger.UnitTests.TestData;

namespace LeaseLedger.UnitTests.Charges;

public class RentChargingTests
{
    [Fact]
    public void Charging_the_same_month_twice_raises_only_one_charge()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28));
        var today = D(2026, 3, 10);

        var first = RentCharging.RaiseMissing(lease, [], today, Now);
        var second = RentCharging.RaiseMissing(lease, first, today, Now);

        var charge = Assert.Single(first);
        Assert.Equal(D(2026, 3, 1), charge.BillingMonth);
        Assert.Equal(1000m, charge.Amount);
        Assert.Empty(second);
    }

    [Fact]
    public void Running_the_daily_job_every_day_of_a_month_raises_exactly_one_charge()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28));
        var charges = new List<Charge>();

        for (var day = D(2026, 3, 1); day <= D(2026, 3, 31); day = day.AddDays(1))
        {
            charges.AddRange(LeaseBilling.Run(lease, charges, [], day, expiryNoticeDays: 60, Now).RaisedCharges);
        }

        var charge = Assert.Single(charges);
        Assert.Equal(D(2026, 3, 1), charge.BillingMonth);
    }

    [Fact]
    public void A_month_that_was_charged_and_later_reduced_is_not_charged_again()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28));
        var march = Assert.Single(RentCharging.RaiseMissing(lease, [], D(2026, 3, 1), Now));
        march.ReduceTo(0m, "Waived", Now);

        Assert.Empty(RentCharging.RaiseMissing(lease, [march], D(2026, 3, 20), Now));
    }

    [Fact]
    public void Missed_months_are_caught_up_without_repeating_months_already_charged()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 12, 31));
        var january = RentCharging.RaiseMissing(lease, [], D(2026, 1, 5), Now);

        var caughtUp = RentCharging.RaiseMissing(lease, january, D(2026, 3, 10), Now);

        Assert.Equal(new DateOnly?[] { D(2026, 2, 1), D(2026, 3, 1) }, caughtUp.Select(c => c.BillingMonth));
    }

    [Fact]
    public void Months_before_the_lease_was_activated_are_not_back_billed()
    {
        var lease = Active(D(2025, 1, 1), D(2026, 12, 31), activatedOn: D(2026, 3, 5));

        var charges = RentCharging.RaiseMissing(lease, [], D(2026, 3, 5), Now);

        var charge = Assert.Single(charges);
        Assert.Equal(D(2026, 3, 1), charge.BillingMonth);
    }

    [Fact]
    public void A_lease_starting_mid_month_gets_a_prorated_first_charge_due_on_its_start_date()
    {
        var lease = Active(D(2026, 1, 15), D(2027, 1, 14), rent: 1200m, activatedOn: D(2026, 1, 10));

        var charge = Assert.Single(RentCharging.RaiseMissing(lease, [], D(2026, 1, 10), Now));

        Assert.Equal(658.06m, charge.Amount);
        Assert.Equal(D(2026, 1, 15), charge.PeriodStart);
        Assert.Equal(D(2026, 1, 31), charge.PeriodEnd);
        Assert.Equal(D(2026, 1, 15), charge.DueDate);
    }

    [Fact]
    public void Charging_stops_after_the_last_month_and_the_lease_moves_to_ended()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 3, 15));
        var charges = new List<Charge>();

        for (var day = D(2026, 1, 1); day <= D(2026, 4, 10); day = day.AddDays(1))
        {
            charges.AddRange(LeaseBilling.Run(lease, charges, [], day, expiryNoticeDays: 60, Now).RaisedCharges);
        }

        Assert.Equal(new[] { 1000m, 1000m, 483.87m }, charges.Select(c => c.Amount));
        Assert.Equal(LeaseStatus.Ended, lease.Status);
    }

    [Fact]
    public void Draft_leases_are_never_charged()
    {
        var draft = Draft(D(2026, 1, 1), D(2026, 12, 31));

        Assert.Empty(RentCharging.RaiseMissing(draft, [], D(2026, 6, 1), Now));
        Assert.Same(LeaseBillingResult.Nothing, LeaseBilling.Run(draft, [], [], D(2026, 6, 1), 60, Now));
    }

    [Fact]
    public void Raising_a_charge_raises_a_ChargeRaised_event()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28));

        var charge = Assert.Single(RentCharging.RaiseMissing(lease, [], D(2026, 3, 1), Now));

        var raised = Assert.IsType<ChargeRaised>(Assert.Single(charge.DomainEvents));
        Assert.Equal(charge.Id, raised.ChargeId);
        Assert.Equal(lease.Id, raised.LeaseId);
        Assert.Equal(1000m, raised.Amount);
    }

    [Fact]
    public void Expiry_notice_is_raised_once_when_the_end_date_comes_within_the_notice_window()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 6, 30));
        var charges = new List<Charge>();
        var noticeDays = new List<DateOnly>();

        for (var day = D(2026, 4, 1); day <= D(2026, 6, 30); day = day.AddDays(1))
        {
            var result = LeaseBilling.Run(lease, charges, Array.Empty<Payment>(), day, expiryNoticeDays: 60, Now);
            charges.AddRange(result.RaisedCharges);
            if (result.ExpiryNoticeRaised)
            {
                noticeDays.Add(day);
            }
        }

        Assert.Equal(new[] { D(2026, 5, 1) }, noticeDays);
        Assert.Single(lease.DomainEvents.OfType<LeaseNearingExpiry>());
    }
}
