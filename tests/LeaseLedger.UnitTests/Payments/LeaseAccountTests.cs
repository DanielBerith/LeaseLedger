using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Ledger;
using LeaseLedger.Domain.Payments;
using static LeaseLedger.UnitTests.TestData;

namespace LeaseLedger.UnitTests.Payments;

/// <summary>Allocation applied to real charges and payments, including credit carried to the next charge.</summary>
public class LeaseAccountTests
{
    [Fact]
    public void Credit_from_an_overpayment_goes_against_the_next_charge()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28));
        var charges = RentCharging.RaiseMissing(lease, [], D(2026, 3, 5), Now).ToList();
        var payment = Pay(lease, 1300m, D(2026, 3, 5));

        LeaseAccount.ApplyCredit(charges, [payment], Now);

        Assert.True(charges[0].IsSettled);
        Assert.Equal(300m, payment.UnappliedAmount);

        var result = LeaseBilling.Run(lease, charges, [payment], D(2026, 4, 2), expiryNoticeDays: 60, Now);

        var april = Assert.Single(result.RaisedCharges);
        Assert.Equal(300m, april.AmountPaid);
        Assert.Equal(700m, april.Outstanding);
        Assert.Equal(0m, payment.UnappliedAmount);
    }

    [Fact]
    public void A_part_payment_keeps_the_lease_in_arrears_until_the_balance_is_paid()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28));
        var charges = LeaseBilling.Run(lease, [], [], D(2026, 3, 10), 60, Now).RaisedCharges.ToList();

        Assert.Equal(D(2026, 3, 2), lease.ArrearsSince);
        var wentIntoArrears = Assert.Single(lease.DomainEvents.OfType<LeaseWentIntoArrears>());
        Assert.Equal(1000m, wentIntoArrears.OverdueAmount);
        Assert.Equal(9, wentIntoArrears.DaysOverdue);

        var partPayment = Pay(lease, 400m, D(2026, 3, 10));
        LeaseAccount.ApplyCredit(charges, [partPayment], Now);
        var overdue = LeaseAccount.Overdue(charges, D(2026, 3, 10));
        lease.UpdateArrearsStatus(overdue.Amount, overdue.OldestDueDate, D(2026, 3, 10), Now);

        Assert.Equal(600m, overdue.Amount);
        Assert.NotNull(lease.ArrearsSince);

        var balance = Pay(lease, 600m, D(2026, 3, 11));
        LeaseAccount.ApplyCredit(charges, [partPayment, balance], Now);
        overdue = LeaseAccount.Overdue(charges, D(2026, 3, 11));
        lease.UpdateArrearsStatus(overdue.Amount, overdue.OldestDueDate, D(2026, 3, 11), Now);

        Assert.Equal(OverdueSummary.None, overdue);
        Assert.Null(lease.ArrearsSince);
        Assert.Single(lease.DomainEvents.OfType<LeaseArrearsCleared>());
        Assert.True(charges[0].IsSettled);
        Assert.Equal(new[] { 400m, 600m }, new[] { partPayment, balance }.Select(p => p.Allocations.Single().Amount));
    }

    [Fact]
    public void Terminating_mid_month_reduces_that_month_and_returns_the_overpaid_part_as_credit()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28), rent: 1200m);
        var charges = RentCharging.RaiseMissing(lease, [], D(2026, 3, 1), Now).ToList();
        var payment = Pay(lease, 1200m, D(2026, 3, 1));
        LeaseAccount.ApplyCredit(charges, [payment], Now);

        lease.Terminate("Renter relocated", effectiveDate: D(2026, 3, 15), today: D(2026, 3, 20), Now);
        var result = LeaseBilling.Run(lease, charges, [payment], D(2026, 3, 20), 60, Now);

        // 1200 × 15 / 31 = 580.645… → 580.65
        Assert.Equal(1, result.ChargesAdjusted);
        Assert.Empty(result.RaisedCharges);
        Assert.Equal(580.65m, charges[0].Amount);
        Assert.Equal(1200m, charges[0].OriginalAmount);
        Assert.True(charges[0].IsSettled);
        Assert.Equal(619.35m, payment.UnappliedAmount);
        Assert.Equal(580.65m, Assert.Single(payment.Allocations).Amount);
    }

    private static Payment Pay(Lease lease, decimal amount, DateOnly on) =>
        Payment.Record(lease, amount, on, PaymentMethod.BankTransfer, reference: null, notes: null, today: on, Now);
}
