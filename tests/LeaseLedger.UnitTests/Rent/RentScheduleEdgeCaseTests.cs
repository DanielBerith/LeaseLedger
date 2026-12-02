using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Rent;
using static LeaseLedger.UnitTests.TestData;

namespace LeaseLedger.UnitTests.Rent;

public class RentScheduleEdgeCaseTests
{
    [Theory]
    [InlineData("2024-03-01", "2024-01-01", 0)]
    [InlineData("2024-03-01", "2024-03-01", 0)]
    [InlineData("2024-03-01", "2025-02-28", 0)]
    [InlineData("2024-03-01", "2025-03-01", 1)]
    [InlineData("2024-03-01", "2027-03-01", 3)]
    [InlineData("2024-02-29", "2025-02-27", 0)]
    [InlineData("2024-02-29", "2025-02-28", 1)]
    [InlineData("2024-02-29", "2028-02-29", 4)]
    public void The_lease_year_counts_anniversaries_on_or_before_the_date(string start, string date, int expected)
    {
        Assert.Equal(expected, RentSchedule.LeaseYearIndex(DateOnly.Parse(start), DateOnly.Parse(date)));
    }

    [Fact]
    public void The_schedule_covers_every_day_of_the_lease_exactly_once()
    {
        var terms = new LeaseTerms(D(2026, 1, 15), D(2027, 1, 14), 1200m, 3m, 1);

        var lines = RentSchedule.Build(terms);

        Assert.Equal(13, lines.Count);
        Assert.Equal(365, lines.Sum(l => l.DaysBilled));
        Assert.Equal(terms.StartDate, lines[0].PeriodStart);
        Assert.Equal(terms.EndDate, lines[^1].PeriodEnd);
        for (var i = 1; i < lines.Count; i++)
        {
            Assert.Equal(lines[i - 1].PeriodEnd.AddDays(1), lines[i].PeriodStart);
        }
    }

    [Fact]
    public void A_lease_shorter_than_a_year_has_a_single_rate()
    {
        var rate = Assert.Single(RentSchedule.Rates(new LeaseTerms(D(2026, 1, 1), D(2026, 6, 30), 900m, 5m, 1)));

        Assert.Equal(1, rate.LeaseYear);
        Assert.Equal(900m, rate.MonthlyRent);
    }

    [Fact]
    public void Five_years_of_escalation_compound_on_the_rounded_rent()
    {
        var terms = new LeaseTerms(D(2026, 1, 1), D(2030, 12, 31), 2000m, 5m, 1);

        var rates = RentSchedule.Rates(terms);

        // 2000 → 2100 → 2205 → 2315.25 → 2431.0125 rounds to 2431.01
        Assert.Equal(new[] { 2000m, 2100m, 2205m, 2315.25m, 2431.01m }, rates.Select(r => r.MonthlyRent));
        Assert.Equal(2431.01m, RentSchedule.RateForLeaseYear(terms, 4));
    }

    [Fact]
    public void Terms_that_end_before_they_start_have_no_schedule()
    {
        var terms = new LeaseTerms(D(2026, 3, 1), D(2026, 2, 28), 1000m, 0m, 1);

        Assert.Empty(RentSchedule.Build(terms));
        Assert.Empty(RentSchedule.Rates(terms));
        Assert.Null(RentSchedule.ForMonth(terms, D(2026, 3, 1)));
    }

    [Fact]
    public void A_due_day_of_29_falls_on_28_February_except_in_leap_years()
    {
        var terms = new LeaseTerms(D(2027, 1, 1), D(2028, 12, 31), 1000m, 0m, 29);

        Assert.Equal(D(2027, 2, 28), RentSchedule.ForMonth(terms, D(2027, 2, 1))!.DueDate);
        Assert.Equal(D(2028, 2, 29), RentSchedule.ForMonth(terms, D(2028, 2, 1))!.DueDate);
        Assert.Equal(D(2027, 3, 29), RentSchedule.ForMonth(terms, D(2027, 3, 1))!.DueDate);
    }

    [Fact]
    public void Months_outside_the_lease_have_no_line()
    {
        var terms = new LeaseTerms(D(2026, 3, 10), D(2026, 9, 20), 1000m, 0m, 1);

        Assert.Null(RentSchedule.ForMonth(terms, D(2026, 2, 15)));
        Assert.Null(RentSchedule.ForMonth(terms, D(2026, 10, 1)));
        Assert.NotNull(RentSchedule.ForMonth(terms, D(2026, 9, 30)));
    }

    [Fact]
    public void An_early_termination_shortens_the_schedule()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 12, 31));
        lease.Terminate("Leaving", D(2026, 4, 10), D(2026, 4, 10), Now);

        var lines = RentSchedule.Build(lease.Terms);

        Assert.Equal(4, lines.Count);
        Assert.Equal(10, lines[^1].DaysBilled);
        Assert.Equal(333.33m, lines[^1].Amount);
    }
}
