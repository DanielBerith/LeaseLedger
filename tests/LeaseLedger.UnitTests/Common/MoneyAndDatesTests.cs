using LeaseLedger.Domain.Common;
using static LeaseLedger.UnitTests.TestData;

namespace LeaseLedger.UnitTests.Common;

public class MoneyTests
{
    [Theory]
    [InlineData(2.345, 2.35)]
    [InlineData(2.344, 2.34)]
    [InlineData(-2.345, -2.35)]
    [InlineData(0.005, 0.01)]
    [InlineData(10, 10)]
    public void Rounds_to_cents_with_midpoints_away_from_zero(double input, double expected)
    {
        Assert.Equal((decimal)expected, Money.Round((decimal)input));
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(10.5, true)]
    [InlineData(10.55, true)]
    [InlineData(10.555, false)]
    public void Only_amounts_with_at_most_two_decimals_have_a_valid_scale(double amount, bool expected)
    {
        Assert.Equal(expected, Money.HasValidScale((decimal)amount));
    }

    [Fact]
    public void A_positive_amount_with_cents_is_accepted_as_is()
    {
        Assert.Equal(1234.56m, Money.RequirePositive(1234.56m, "Test.Amount", "Amount"));
    }

    [Theory]
    [InlineData(0, "greater than zero")]
    [InlineData(-1, "greater than zero")]
    [InlineData(1.001, "two decimal places")]
    public void Zero_negative_or_sub_cent_amounts_are_rejected(double amount, string expectedMessage)
    {
        var error = Assert.Throws<DomainException>(() => Money.RequirePositive((decimal)amount, "Test.Amount", "Amount"));

        Assert.Equal("Test.Amount", error.Code);
        Assert.Contains(expectedMessage, error.Message);
    }
}

public class DatesTests
{
    [Theory]
    [InlineData("2026-02-14", "2026-02-01", "2026-02-28", 28)]
    [InlineData("2028-02-14", "2028-02-01", "2028-02-29", 29)]
    [InlineData("2026-12-31", "2026-12-01", "2026-12-31", 31)]
    [InlineData("2026-04-01", "2026-04-01", "2026-04-30", 30)]
    public void Month_boundaries_follow_the_calendar(string date, string first, string last, int days)
    {
        var value = DateOnly.Parse(date);

        Assert.Equal(DateOnly.Parse(first), value.FirstOfMonth());
        Assert.Equal(DateOnly.Parse(last), value.LastOfMonth());
        Assert.Equal(days, value.DaysInMonth());
    }

    [Fact]
    public void Inclusive_day_counts_include_both_ends()
    {
        Assert.Equal(1, D(2026, 3, 5).InclusiveDaysTo(D(2026, 3, 5)));
        Assert.Equal(31, D(2026, 1, 1).InclusiveDaysTo(D(2026, 1, 31)));
        Assert.Equal(366, D(2028, 1, 1).InclusiveDaysTo(D(2028, 12, 31)));
    }

    [Fact]
    public void Days_until_is_negative_for_earlier_dates()
    {
        Assert.Equal(9, D(2026, 3, 1).DaysUntil(D(2026, 3, 10)));
        Assert.Equal(-9, D(2026, 3, 10).DaysUntil(D(2026, 3, 1)));
        Assert.Equal(0, D(2026, 3, 10).DaysUntil(D(2026, 3, 10)));
    }

    [Fact]
    public void Min_max_and_clamp_pick_the_right_date()
    {
        var early = D(2026, 1, 1);
        var middle = D(2026, 6, 15);
        var late = D(2026, 12, 31);

        Assert.Equal(early, Dates.Min(early, late));
        Assert.Equal(late, Dates.Max(early, late));
        Assert.Equal(middle, Dates.Clamp(middle, early, late));
        Assert.Equal(early, Dates.Clamp(D(2025, 6, 1), early, late));
        Assert.Equal(late, Dates.Clamp(D(2027, 6, 1), early, late));
    }
}
