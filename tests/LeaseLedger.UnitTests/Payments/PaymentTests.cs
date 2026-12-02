using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Payments;
using static LeaseLedger.UnitTests.TestData;

namespace LeaseLedger.UnitTests.Payments;

public class PaymentTests
{
    private readonly Lease _lease = Active(D(2026, 1, 1), D(2026, 12, 31));

    [Fact]
    public void A_new_payment_is_entirely_unapplied_and_raises_PaymentRecorded()
    {
        var payment = Pay(_lease, 750m, D(2026, 1, 5), reference: "  TX-1  ");

        Assert.Equal(_lease.Id, payment.LeaseId);
        Assert.Equal(750m, payment.UnappliedAmount);
        Assert.Equal(0m, payment.AppliedAmount);
        Assert.Equal("TX-1", payment.Reference);
        Assert.Empty(payment.Allocations);
        var recorded = Assert.IsType<PaymentRecorded>(Assert.Single(payment.DomainEvents));
        Assert.Equal(payment.Id, recorded.PaymentId);
        Assert.Equal(750m, recorded.Amount);
    }

    [Fact]
    public void Payments_cannot_be_recorded_against_a_draft()
    {
        var draft = Draft(D(2026, 1, 1), D(2026, 12, 31));

        var error = Assert.Throws<DomainException>(() => Pay(draft, 100m, D(2026, 1, 5)));

        Assert.Equal("Payment.LeaseNotActivated", error.Code);
        Assert.Equal(DomainErrorKind.Conflict, error.Kind);
    }

    [Fact]
    public void Payments_can_still_be_recorded_after_a_lease_has_finished()
    {
        _lease.Terminate("Renter left", D(2026, 3, 31), D(2026, 4, 1), Now);

        var payment = Pay(_lease, 500m, D(2026, 4, 10));

        Assert.Equal(500m, payment.Amount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(10.005)]
    public void Invalid_amounts_are_rejected(double amount)
    {
        Assert.Equal("Payment.Amount", Assert.Throws<DomainException>(() => Pay(_lease, (decimal)amount, D(2026, 1, 5))).Code);
    }

    [Fact]
    public void A_payment_cannot_be_dated_in_the_future()
    {
        var error = Assert.Throws<DomainException>(() =>
            Payment.Record(_lease, 100m, D(2026, 1, 6), PaymentMethod.Cash, null, null, today: D(2026, 1, 5), Now));

        Assert.Equal("Payment.ReceivedInFuture", error.Code);
    }

    [Fact]
    public void Unknown_payment_methods_and_overlong_references_are_rejected()
    {
        Assert.Equal("Payment.Method", Assert.Throws<DomainException>(() =>
            Payment.Record(_lease, 100m, D(2026, 1, 5), (PaymentMethod)42, null, null, D(2026, 1, 5), Now)).Code);
        Assert.Equal("Payment.Reference", Assert.Throws<DomainException>(() =>
            Pay(_lease, 100m, D(2026, 1, 5), reference: new string('r', Payment.MaxReferenceLength + 1))).Code);
    }

    [Fact]
    public void Allocating_marks_the_charge_paid_and_reduces_the_unapplied_amount()
    {
        var charge = JanuaryCharge();
        var payment = Pay(_lease, 1200m, D(2026, 1, 5));

        payment.AllocateTo(charge, 1000m, Now);

        Assert.True(charge.IsSettled);
        Assert.Equal(1000m, charge.AmountPaid);
        Assert.Equal(200m, payment.UnappliedAmount);
        Assert.Equal(1000m, payment.AppliedAmount);
        var allocation = Assert.Single(payment.Allocations);
        Assert.Equal(charge.Id, allocation.ChargeId);
        Assert.Equal(_lease.Id, allocation.LeaseId);
    }

    [Fact]
    public void A_payment_cannot_be_allocated_to_another_lease_or_beyond_what_is_available()
    {
        var otherLease = Active(D(2026, 1, 1), D(2026, 12, 31), unitId: UnitB);
        var otherCharge = Assert.Single(RentCharging.RaiseMissing(otherLease, [], D(2026, 1, 1), Now));
        var charge = JanuaryCharge();
        var payment = Pay(_lease, 300m, D(2026, 1, 5));

        Assert.Throws<InvalidOperationException>(() => payment.AllocateTo(otherCharge, 100m, Now));
        Assert.Throws<InvalidOperationException>(() => payment.AllocateTo(charge, 301m, Now));
        Assert.Throws<InvalidOperationException>(() => payment.AllocateTo(charge, 0m, Now));
        Assert.Equal(300m, payment.UnappliedAmount);
        Assert.Equal(0m, charge.AmountPaid);
    }

    [Fact]
    public void A_charge_cannot_be_paid_more_than_it_owes()
    {
        var charge = JanuaryCharge();
        var payment = Pay(_lease, 5000m, D(2026, 1, 5));

        Assert.Throws<InvalidOperationException>(() => payment.AllocateTo(charge, 1000.01m, Now));
    }

    [Fact]
    public void Releasing_takes_back_the_most_recent_allocation_first()
    {
        var charge = JanuaryCharge();
        var payment = Pay(_lease, 1000m, D(2026, 1, 5));
        payment.AllocateTo(charge, 400m, Now);
        payment.AllocateTo(charge, 600m, Now.AddMinutes(1));

        var released = payment.ReleaseFrom(charge, 700m, Now.AddMinutes(2));

        Assert.Equal(700m, released);
        Assert.Equal(300m, Assert.Single(payment.Allocations).Amount);
        Assert.Equal(300m, charge.AmountPaid);
        Assert.False(charge.IsSettled);
        Assert.Equal(700m, payment.UnappliedAmount);
    }

    [Fact]
    public void Releasing_from_a_charge_the_payment_never_paid_changes_nothing()
    {
        var charge = JanuaryCharge();
        var payment = Pay(_lease, 1000m, D(2026, 1, 5));

        Assert.Equal(0m, payment.ReleaseFrom(charge, 500m, Now));
        Assert.Equal(1000m, payment.UnappliedAmount);
    }

    private Charge JanuaryCharge() => Assert.Single(RentCharging.RaiseMissing(_lease, [], D(2026, 1, 1), Now));

    private static Payment Pay(Lease lease, decimal amount, DateOnly on, string? reference = null) =>
        Payment.Record(lease, amount, on, PaymentMethod.BankTransfer, reference, notes: null, today: on, Now);
}
