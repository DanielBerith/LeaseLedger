using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Rent;
using static LeaseLedger.UnitTests.TestData;

namespace LeaseLedger.UnitTests.Rent;

public class RentScheduleTests
{
    [Fact]
    public void Rent_escalates_on_each_anniversary_and_compounds()
    {
        var terms = new LeaseTerms(D(2024, 3, 1), D(2027, 2, 28), 1000m, 3m, 1);

        var schedule = RentSchedule.Build(terms);

        Assert.Equal(36, schedule.Count);
        Assert.Equal(1000m, LineFor(schedule, 2025, 2).Amount);
        Assert.Equal(1030m, LineFor(schedule, 2025, 3).Amount);
        Assert.Equal(1030m, LineFor(schedule, 2026, 2).Amount);
        Assert.Equal(1060.90m, LineFor(schedule, 2026, 3).Amount);
        Assert.All(schedule, line => Assert.False(line.IncludesEscalation));
    }

    [Fact]
    public void Mid_month_anniversary_bills_old_rate_before_it_and_new_rate_from_it()
    {
        var terms = new LeaseTerms(D(2025, 3, 15), D(2027, 3, 14), 1000m, 3m, 1);

        var march2026 = RentSchedule.ForMonth(terms, D(2026, 3, 1))!;

        Assert.True(march2026.IncludesEscalation);
        Assert.False(march2026.IsProrated);
        Assert.Collection(
            march2026.Segments,
            before =>
            {
                Assert.Equal(D(2026, 3, 1), before.From);
                Assert.Equal(D(2026, 3, 14), before.To);
                Assert.Equal(14, before.Days);
                Assert.Equal(1000m, before.MonthlyRate);
            },
            after =>
            {
                Assert.Equal(D(2026, 3, 15), after.From);
                Assert.Equal(D(2026, 3, 31), after.To);
                Assert.Equal(17, after.Days);
                Assert.Equal(1030m, after.MonthlyRate);
            });

        // (14 × 1000 + 17 × 1030) / 31 = 1016.4516…
        Assert.Equal(1016.45m, march2026.Amount);
        Assert.Equal(1030m, RentSchedule.ForMonth(terms, D(2026, 4, 1))!.Amount);
    }

    [Fact]
    public void The_day_before_the_anniversary_is_old_rate_and_the_anniversary_is_new_rate()
    {
        var terms = new LeaseTerms(D(2025, 3, 15), D(2027, 3, 14), 1000m, 3m, 1);

        Assert.Equal(1000m, RentSchedule.MonthlyRateOn(terms, D(2026, 3, 14)));
        Assert.Equal(1030m, RentSchedule.MonthlyRateOn(terms, D(2026, 3, 15)));
        Assert.Equal(1030m, RentSchedule.MonthlyRateOn(terms, D(2027, 3, 14))); // day before the 2nd anniversary
        Assert.Equal(1060.90m, RentSchedule.MonthlyRateOn(terms, D(2027, 3, 15)));
    }

    [Fact]
    public void Each_year_is_rounded_to_cents_before_the_next_escalation()
    {
        var terms = new LeaseTerms(D(2024, 1, 1), D(2026, 12, 31), 1234.56m, 2.5m, 1);

        var rates = RentSchedule.Rates(terms);

        // 1234.56 × 1.025 = 1265.424 → 1265.42;  1265.42 × 1.025 = 1297.0555 → 1297.06
        Assert.Equal(new[] { 1234.56m, 1265.42m, 1297.06m }, rates.Select(r => r.MonthlyRent));
        Assert.Equal(new[] { D(2024, 1, 1), D(2025, 1, 1), D(2026, 1, 1) }, rates.Select(r => r.EffectiveFrom));
        Assert.Equal(new[] { 1, 2, 3 }, rates.Select(r => r.LeaseYear));
    }

    [Fact]
    public void A_lease_starting_on_29_February_escalates_on_28_February_in_other_years()
    {
        var terms = new LeaseTerms(D(2024, 2, 29), D(2026, 2, 27), 1000m, 3m, 1);

        var february2025 = RentSchedule.ForMonth(terms, D(2025, 2, 1))!;

        // 27 days at 1000 + 1 day at 1030, over 28 days = 1001.0714…
        Assert.Equal(D(2025, 2, 28), february2025.Segments[1].From);
        Assert.Equal(1001.07m, february2025.Amount);
    }

    [Fact]
    public void Zero_escalation_keeps_rent_flat_for_the_whole_lease()
    {
        var terms = new LeaseTerms(D(2024, 1, 1), D(2026, 12, 31), 950m, 0m, 1);

        Assert.All(RentSchedule.Build(terms), line => Assert.Equal(950m, line.Amount));
    }

    [Fact]
    public void Due_date_uses_the_last_day_of_short_months_and_never_falls_before_the_lease_starts()
    {
        var dueOn31st = new LeaseTerms(D(2026, 1, 15), D(2026, 12, 31), 1000m, 0m, 31);
        var dueOn1st = dueOn31st with { PaymentDueDay = 1 };

        Assert.Equal(D(2026, 1, 31), RentSchedule.ForMonth(dueOn31st, D(2026, 1, 1))!.DueDate);
        Assert.Equal(D(2026, 2, 28), RentSchedule.ForMonth(dueOn31st, D(2026, 2, 1))!.DueDate);
        Assert.Equal(D(2026, 1, 15), RentSchedule.ForMonth(dueOn1st, D(2026, 1, 1))!.DueDate);
        Assert.Equal(D(2026, 2, 1), RentSchedule.ForMonth(dueOn1st, D(2026, 2, 1))!.DueDate);
    }

    private static RentScheduleLine LineFor(IEnumerable<RentScheduleLine> schedule, int year, int month) =>
        schedule.Single(line => line.Month == D(year, month, 1));
}
