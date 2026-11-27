using LeaseLedger.Domain.Payments;
using static LeaseLedger.UnitTests.TestData;

namespace LeaseLedger.UnitTests.Payments;

public class PaymentAllocatorTests
{
    [Fact]
    public void A_part_payment_goes_to_the_oldest_charge_and_leaves_the_rest_owing()
    {
        var january = Charge(month: 1, outstanding: 1000m);
        var february = Charge(month: 2, outstanding: 1000m);

        var plan = PaymentAllocator.Allocate([february, january], [Paid(600m)]);

        var allocation = Assert.Single(plan.Allocations);
        Assert.Equal(january.ChargeId, allocation.ChargeId);
        Assert.Equal(600m, allocation.Amount);
        Assert.Equal(400m, plan.OutstandingAfter[january.ChargeId]);
        Assert.Equal(1000m, plan.OutstandingAfter[february.ChargeId]);
        Assert.Equal(0m, plan.RemainingCredit);
    }

    [Fact]
    public void A_payment_larger_than_the_oldest_charge_moves_on_to_the_next()
    {
        var january = Charge(month: 1, outstanding: 1000m);
        var february = Charge(month: 2, outstanding: 1000m);

        var plan = PaymentAllocator.Allocate([january, february], [Paid(1500m)]);

        Assert.Equal(0m, plan.OutstandingAfter[january.ChargeId]);
        Assert.Equal(500m, plan.OutstandingAfter[february.ChargeId]);
        Assert.Equal(1500m, plan.TotalAllocated);
    }

    [Fact]
    public void An_overpayment_settles_everything_and_keeps_the_rest_as_credit()
    {
        var january = Charge(month: 1, outstanding: 1000m);
        var february = Charge(month: 2, outstanding: 1000m);
        var payment = Paid(2300m);

        var plan = PaymentAllocator.Allocate([january, february], [payment]);

        Assert.All(plan.OutstandingAfter.Values, outstanding => Assert.Equal(0m, outstanding));
        Assert.Equal(300m, plan.CreditAfter[payment.PaymentId]);
    }

    [Fact]
    public void A_partly_paid_charge_is_finished_before_newer_charges()
    {
        var january = Charge(month: 1, outstanding: 250.50m);
        var february = Charge(month: 2, outstanding: 1000m);

        var plan = PaymentAllocator.Allocate([february, january], [Paid(300m)]);

        Assert.Equal(0m, plan.OutstandingAfter[january.ChargeId]);
        Assert.Equal(950.50m, plan.OutstandingAfter[february.ChargeId]);
    }

    [Fact]
    public void Older_payments_are_used_before_newer_ones()
    {
        var charge = Charge(month: 1, outstanding: 600m);
        var later = Paid(300m, receivedDay: 2);
        var earlier = Paid(500m, receivedDay: 1);

        var plan = PaymentAllocator.Allocate([charge], [later, earlier]);

        Assert.Equal(0m, plan.CreditAfter[earlier.PaymentId]);
        Assert.Equal(200m, plan.CreditAfter[later.PaymentId]);
    }

    [Fact]
    public void With_nothing_owing_the_whole_payment_is_credit()
    {
        var payment = Paid(750m);

        var plan = PaymentAllocator.Allocate([], [payment]);

        Assert.Empty(plan.Allocations);
        Assert.Equal(750m, plan.CreditAfter[payment.PaymentId]);
    }

    private static OpenCharge Charge(int month, decimal outstanding) =>
        new(Guid.NewGuid(), D(2026, month, 1), D(2026, month, 1), Now, outstanding);

    private static AvailableCredit Paid(decimal amount, int receivedDay = 1) =>
        new(Guid.NewGuid(), D(2026, 4, receivedDay), Now, amount);
}
