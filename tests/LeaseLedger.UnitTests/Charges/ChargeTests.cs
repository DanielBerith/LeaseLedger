using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Payments;
using LeaseLedger.Domain.Rent;
using static LeaseLedger.UnitTests.TestData;

namespace LeaseLedger.UnitTests.Charges;

public class ChargeTests
{
    [Fact]
    public void A_full_month_is_described_by_month_and_year()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28));

        var charge = Assert.Single(RentCharging.RaiseMissing(lease, [], D(2026, 3, 1), Now));

        Assert.Equal("Rent March 2026", charge.Description);
        Assert.Equal(ChargeType.Rent, charge.Type);
        Assert.Equal(D(2026, 3, 1), charge.ChargeDate);
        Assert.Equal(1000m, charge.OriginalAmount);
        Assert.False(charge.IsSettled);
        Assert.Equal(1000m, charge.Outstanding);
    }

    [Fact]
    public void A_prorated_month_shows_the_days_billed()
    {
        var lease = Active(D(2026, 1, 15), D(2027, 1, 14), activatedOn: D(2026, 1, 10));

        var charge = Assert.Single(RentCharging.RaiseMissing(lease, [], D(2026, 1, 10), Now));

        Assert.Equal("Rent January 2026 (15 Jan to 31 Jan, prorated)", charge.Description);
    }

    [Fact]
    public void A_month_with_a_mid_month_escalation_says_when_it_starts()
    {
        var lease = Active(D(2025, 3, 15), D(2027, 3, 14), escalation: 3m, activatedOn: D(2026, 3, 1));

        var charge = Assert.Single(RentCharging.RaiseMissing(lease, [], D(2026, 3, 1), Now));

        Assert.Equal("Rent March 2026 (escalation from 15 Mar)", charge.Description);
        Assert.Equal(1016.45m, charge.Amount);
    }

    [Fact]
    public void A_charge_is_overdue_only_after_its_due_date_and_only_while_unpaid()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28));
        var charge = Assert.Single(RentCharging.RaiseMissing(lease, [], D(2026, 3, 1), Now));

        Assert.False(charge.IsOverdueOn(D(2026, 3, 1)));
        Assert.True(charge.IsOverdueOn(D(2026, 3, 2)));

        Payment.Record(lease, 1000m, D(2026, 3, 2), PaymentMethod.Cash, null, null, D(2026, 3, 2), Now).AllocateTo(charge, 1000m, Now);

        Assert.False(charge.IsOverdueOn(D(2026, 3, 2)));
    }

    [Theory]
    [InlineData(1000.01)]
    [InlineData(-1)]
    [InlineData(500.005)]
    public void A_charge_can_only_be_reduced_to_a_valid_lower_amount(double newAmount)
    {
        var charge = Assert.Single(RentCharging.RaiseMissing(Active(D(2026, 3, 1), D(2027, 2, 28)), [], D(2026, 3, 1), Now));

        var error = Assert.Throws<DomainException>(() => charge.ReduceTo((decimal)newAmount, "Adjustment", Now));

        Assert.Equal("Charge.InvalidAdjustment", error.Code);
    }

    [Fact]
    public void A_charge_cannot_be_reduced_below_what_has_been_paid()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28));
        var charge = Assert.Single(RentCharging.RaiseMissing(lease, [], D(2026, 3, 1), Now));
        Payment.Record(lease, 400m, D(2026, 3, 1), PaymentMethod.Cash, null, null, D(2026, 3, 1), Now).AllocateTo(charge, 400m, Now);

        Assert.Equal("Charge.PaidAboveAdjustment", Assert.Throws<DomainException>(() => charge.ReduceTo(399.99m, "Adjustment", Now)).Code);

        charge.ReduceTo(400m, "Agreed reduction", Now);

        Assert.Equal(400m, charge.Amount);
        Assert.Equal(1000m, charge.OriginalAmount);
        Assert.Equal("Agreed reduction", charge.AdjustmentNote);
        Assert.True(charge.IsSettled);
    }

    [Fact]
    public void Long_adjustment_notes_are_truncated_to_fit()
    {
        var charge = Assert.Single(RentCharging.RaiseMissing(Active(D(2026, 3, 1), D(2027, 2, 28)), [], D(2026, 3, 1), Now));

        charge.ReduceTo(0m, new string('n', Charge.MaxAdjustmentNoteLength + 50), Now);

        Assert.Equal(Charge.MaxAdjustmentNoteLength, charge.AdjustmentNote!.Length);
    }

    [Fact]
    public void A_rent_charge_needs_a_positive_amount()
    {
        var emptyLine = new RentScheduleLine(D(2026, 3, 1), D(2026, 3, 1), D(2026, 3, 31), 31, 31, [], 0m, D(2026, 3, 1));

        Assert.Throws<ArgumentException>(() => Charge.ForRent(Guid.NewGuid(), emptyLine, Now));
    }
}
