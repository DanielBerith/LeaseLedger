using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Ledger;
using LeaseLedger.Domain.Payments;
using static LeaseLedger.UnitTests.TestData;

namespace LeaseLedger.UnitTests.Ledger;

public class LeaseBillingTests
{
    private const int NoticeDays = 60;

    [Fact]
    public void A_retroactive_termination_zeroes_later_months_and_returns_their_payments_as_credit()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 12, 31));
        var charges = RentCharging.RaiseMissing(lease, [], D(2026, 3, 5), Now).ToList();
        var payment = Pay(lease, 3000m, D(2026, 3, 5));
        LeaseAccount.ApplyCredit(charges, [payment], Now);

        lease.Terminate("Left without notice", D(2026, 1, 31), D(2026, 3, 10), Now);
        var result = LeaseBilling.Run(lease, charges, [payment], D(2026, 3, 10), NoticeDays, Now);

        Assert.Equal(2, result.ChargesAdjusted);
        Assert.Empty(result.RaisedCharges);
        Assert.Equal(new[] { 1000m, 0m, 0m }, charges.OrderBy(c => c.BillingMonth).Select(c => c.Amount));
        Assert.All(charges, c => Assert.True(c.IsSettled));
        Assert.Equal(2000m, payment.UnappliedAmount);
    }

    [Fact]
    public void Billing_a_terminated_lease_again_changes_nothing()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 12, 31));
        var charges = RentCharging.RaiseMissing(lease, [], D(2026, 3, 5), Now).ToList();
        var payment = Pay(lease, 3000m, D(2026, 3, 5));
        LeaseAccount.ApplyCredit(charges, [payment], Now);
        lease.Terminate("Left without notice", D(2026, 2, 14), D(2026, 3, 10), Now);
        LeaseBilling.Run(lease, charges, [payment], D(2026, 3, 10), NoticeDays, Now);
        var amountsAfterFirstRun = charges.Select(c => c.Amount).ToList();

        var second = LeaseBilling.Run(lease, charges, [payment], D(2026, 3, 11), NoticeDays, Now);

        Assert.Equal(0, second.ChargesAdjusted);
        Assert.Empty(second.RaisedCharges);
        Assert.Equal(amountsAfterFirstRun, charges.Select(c => c.Amount));
        Assert.Equal(new[] { 1000m, 500m, 0m }, charges.OrderBy(c => c.BillingMonth).Select(c => c.Amount));
        Assert.Equal(1500m, payment.UnappliedAmount);
    }

    [Fact]
    public void Going_into_arrears_is_reported_once_however_long_it_lasts()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28));
        var charges = new List<Charge>();
        var daysReported = new List<DateOnly>();

        for (var day = D(2026, 3, 1); day <= D(2026, 3, 31); day = day.AddDays(1))
        {
            var result = LeaseBilling.Run(lease, charges, [], day, NoticeDays, Now);
            charges.AddRange(result.RaisedCharges);
            if (result.WentIntoArrears)
            {
                daysReported.Add(day);
            }
        }

        Assert.Equal(new[] { D(2026, 3, 2) }, daysReported);
        Assert.Single(lease.DomainEvents.OfType<LeaseWentIntoArrears>());
        Assert.Equal(D(2026, 3, 2), lease.ArrearsSince);
    }

    [Fact]
    public void Rent_paid_in_advance_covers_the_next_charges_without_any_arrears()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28), activatedOn: D(2026, 2, 20));
        var payment = Pay(lease, 2000m, D(2026, 2, 25));
        var charges = new List<Charge>();

        for (var day = D(2026, 2, 25); day <= D(2026, 4, 10); day = day.AddDays(1))
        {
            charges.AddRange(LeaseBilling.Run(lease, charges, [payment], day, NoticeDays, Now).RaisedCharges);
        }

        Assert.Equal(2, charges.Count);
        Assert.All(charges, c => Assert.True(c.IsSettled));
        Assert.Equal(0m, payment.UnappliedAmount);
        Assert.Null(lease.ArrearsSince);
        Assert.DoesNotContain(lease.DomainEvents, e => e is LeaseWentIntoArrears);
    }

    [Fact]
    public void Arrears_clear_at_the_next_run_once_a_payment_covers_them()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28));
        var charges = LeaseBilling.Run(lease, [], [], D(2026, 3, 10), NoticeDays, Now).RaisedCharges.ToList();
        Assert.NotNull(lease.ArrearsSince);

        var payment = Pay(lease, 1000m, D(2026, 3, 10));
        LeaseBilling.Run(lease, charges, [payment], D(2026, 3, 11), NoticeDays, Now);

        Assert.Null(lease.ArrearsSince);
        Assert.Single(lease.DomainEvents.OfType<LeaseArrearsCleared>());
        Assert.True(Assert.Single(charges).IsSettled);
    }

    [Fact]
    public void An_ended_lease_with_unpaid_rent_stays_in_arrears_and_is_not_charged_again()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 2, 28));
        var charges = new List<Charge>();

        for (var day = D(2026, 1, 1); day <= D(2026, 4, 30); day = day.AddDays(1))
        {
            charges.AddRange(LeaseBilling.Run(lease, charges, [], day, NoticeDays, Now).RaisedCharges);
        }

        Assert.Equal(LeaseStatus.Ended, lease.Status);
        Assert.Equal(2, charges.Count);
        Assert.Equal(D(2026, 1, 2), lease.ArrearsSince);
        Assert.Equal(2000m, LeaseAccount.Overdue(charges, D(2026, 4, 30)).Amount);
        Assert.Single(lease.DomainEvents.OfType<LeaseEnded>());
    }

    [Fact]
    public void Expiry_notice_waits_for_the_window_and_is_never_raised_for_a_terminated_lease()
    {
        var running = Active(D(2026, 1, 1), D(2026, 12, 31));
        var terminated = Active(D(2026, 1, 1), D(2026, 12, 31));
        terminated.Terminate("Leaving", D(2026, 11, 1), D(2026, 11, 1), Now);

        Assert.False(LeaseBilling.Run(running, [], [], D(2026, 6, 1), NoticeDays, Now).ExpiryNoticeRaised);
        Assert.False(LeaseBilling.Run(terminated, [], [], D(2026, 11, 15), NoticeDays, Now).ExpiryNoticeRaised);
        Assert.Null(terminated.ExpiryNoticeRaisedOn);
    }

    [Fact]
    public void A_zero_day_notice_window_fires_on_the_last_day()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 1, 31));

        Assert.False(LeaseBilling.Run(lease, [], [], D(2026, 1, 30), expiryNoticeDays: 0, Now).ExpiryNoticeRaised);

        var lastDay = LeaseBilling.Run(lease, [], [], D(2026, 1, 31), expiryNoticeDays: 0, Now);
        Assert.True(lastDay.ExpiryNoticeRaised);
        Assert.Equal(D(2026, 1, 31), lease.ExpiryNoticeRaisedOn);
        Assert.Equal(0, Assert.Single(lease.DomainEvents.OfType<LeaseNearingExpiry>()).DaysRemaining);
    }

    [Fact]
    public void The_result_totals_the_charges_raised_in_a_catch_up()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 12, 31));

        var result = LeaseBilling.Run(lease, [], [], D(2026, 3, 15), NoticeDays, Now);

        Assert.Equal(3, result.RaisedCharges.Count);
        Assert.Equal(3000m, result.AmountRaised);
        Assert.True(result.WentIntoArrears);
        Assert.False(result.LeaseEnded);
    }

    [Fact]
    public void Credit_from_several_payments_is_used_oldest_payment_first()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28), activatedOn: D(2026, 2, 1));
        var older = Pay(lease, 600m, D(2026, 2, 10));
        var newer = Pay(lease, 600m, D(2026, 2, 20));

        var march = Assert.Single(LeaseBilling.Run(lease, [], [older, newer], D(2026, 3, 1), NoticeDays, Now).RaisedCharges);

        Assert.True(march.IsSettled);
        Assert.Equal(0m, older.UnappliedAmount);
        Assert.Equal(200m, newer.UnappliedAmount);
    }

    private static Payment Pay(Lease lease, decimal amount, DateOnly on) =>
        Payment.Record(lease, amount, on, PaymentMethod.BankTransfer, reference: null, notes: null, today: on, Now);
}
