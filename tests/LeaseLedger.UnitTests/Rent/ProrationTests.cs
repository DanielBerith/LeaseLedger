using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Rent;
using static LeaseLedger.UnitTests.TestData;

namespace LeaseLedger.UnitTests.Rent;

public class ProrationTests
{
    [Fact]
    public void First_month_is_prorated_by_days_when_the_lease_starts_mid_month()
    {
        var terms = new LeaseTerms(D(2026, 1, 15), D(2027, 1, 14), 1200m, 0m, 1);

        var january = RentSchedule.ForMonth(terms, D(2026, 1, 1))!;

        // 15–31 January is 17 of 31 days: 1200 × 17 / 31 = 658.0645…
        Assert.True(january.IsProrated);
        Assert.Equal(17, january.DaysBilled);
        Assert.Equal(31, january.DaysInMonth);
        Assert.Equal(658.06m, january.Amount);
        Assert.Equal(1200m, RentSchedule.ForMonth(terms, D(2026, 2, 1))!.Amount);
    }

    [Fact]
    public void Last_month_is_prorated_by_days_when_the_lease_ends_mid_month()
    {
        var terms = new LeaseTerms(D(2026, 1, 1), D(2026, 6, 10), 1200m, 0m, 1);

        var june = RentSchedule.ForMonth(terms, D(2026, 6, 1))!;

        Assert.Equal(10, june.DaysBilled);
        Assert.Equal(400m, june.Amount);
        Assert.Null(RentSchedule.ForMonth(terms, D(2026, 7, 1)));
    }

    [Fact]
    public void A_lease_starting_and_ending_in_the_same_month_is_billed_only_for_its_days()
    {
        var terms = new LeaseTerms(D(2026, 4, 10), D(2026, 4, 19), 900m, 0m, 1);

        var schedule = RentSchedule.Build(terms);

        var april = Assert.Single(schedule);
        Assert.Equal(10, april.DaysBilled);
        Assert.Equal(300m, april.Amount);
    }

    [Fact]
    public void Leap_year_february_is_prorated_over_29_days()
    {
        var terms = new LeaseTerms(D(2028, 2, 15), D(2029, 2, 14), 1000m, 0m, 1);

        var february = RentSchedule.ForMonth(terms, D(2028, 2, 1))!;

        // 15–29 February is 15 of 29 days: 1000 × 15 / 29 = 517.2413…
        Assert.Equal(15, february.DaysBilled);
        Assert.Equal(29, february.DaysInMonth);
        Assert.Equal(517.24m, february.Amount);
    }

    [Fact]
    public void A_full_month_is_exactly_the_monthly_amount()
    {
        Assert.Equal(1591.35m, Proration.Prorate(1591.35m, D(2026, 3, 1), D(2026, 3, 31)));
    }

    [Fact]
    public void Half_cents_round_away_from_zero()
    {
        // 100.01 × 15 / 30 = 50.005 → 50.01 (banker's rounding would give 50.00)
        Assert.Equal(50.01m, Proration.Prorate(100.01m, D(2026, 4, 1), D(2026, 4, 15)));
    }

    [Fact]
    public void Proration_across_two_months_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => Proration.Prorate(1000m, D(2026, 1, 20), D(2026, 2, 10)));
    }
}
