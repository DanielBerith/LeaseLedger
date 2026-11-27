using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Leases;

namespace LeaseLedger.Domain.Rent;

/// <summary>The monthly rent that applies for one lease year. Lease year 1 starts on the start date.</summary>
public sealed record RentRate(int LeaseYear, DateOnly EffectiveFrom, decimal MonthlyRent);

/// <summary>A run of days inside one month billed at a single monthly rate.</summary>
public sealed record RentSegment(DateOnly From, DateOnly To, int Days, decimal MonthlyRate);

/// <summary>The rent for one calendar month of a lease.</summary>
public sealed record RentScheduleLine(
    DateOnly Month,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    int DaysBilled,
    int DaysInMonth,
    IReadOnlyList<RentSegment> Segments,
    decimal Amount,
    DateOnly DueDate)
{
    /// <summary>The lease covers only part of this month.</summary>
    public bool IsProrated => DaysBilled < DaysInMonth;

    /// <summary>An anniversary falls inside this month, so part of it is billed at the escalated rate.</summary>
    public bool IncludesEscalation => Segments.Count > 1;
}

/// <summary>
/// Works out the rent for each calendar month of a lease.
/// <list type="bullet">
/// <item>Rent is billed per calendar month.</item>
/// <item>On each anniversary of the start date the monthly rent rises by the escalation percentage,
/// compounding, and each year's rent is rounded to cents
/// (year 2 = round(rent × (1 + p)), year 3 = round(year 2 × (1 + p)), and so on).</item>
/// <item>When an anniversary falls mid-month, the days before it are billed at the old rate and
/// the days from it at the new rate, both prorated by days in that month.</item>
/// <item>The first and last months are prorated by days when the lease starts or ends mid-month.</item>
/// <item>Rent is due on <see cref="LeaseTerms.PaymentDueDay"/> (the last day of shorter months),
/// but never before the first day billed in that month or after the last.</item>
/// </list>
/// </summary>
public static class RentSchedule
{
    public static IReadOnlyList<RentScheduleLine> Build(LeaseTerms terms)
    {
        var lines = new List<RentScheduleLine>();
        if (terms.EndDate < terms.StartDate)
        {
            return lines;
        }

        for (var month = terms.StartDate.FirstOfMonth(); month <= terms.EndDate; month = month.AddMonths(1))
        {
            if (ForMonth(terms, month) is { } line)
            {
                lines.Add(line);
            }
        }

        return lines;
    }

    /// <summary>The rent line for the calendar month containing <paramref name="anyDayInMonth"/>, or null if the lease does not cover it.</summary>
    public static RentScheduleLine? ForMonth(LeaseTerms terms, DateOnly anyDayInMonth)
    {
        var firstOfMonth = anyDayInMonth.FirstOfMonth();
        var periodStart = Dates.Max(firstOfMonth, terms.StartDate);
        var periodEnd = Dates.Min(anyDayInMonth.LastOfMonth(), terms.EndDate);
        if (periodStart > periodEnd)
        {
            return null;
        }

        var segments = new List<RentSegment>();
        var yearIndex = LeaseYearIndex(terms.StartDate, periodStart);
        var segmentStart = periodStart;
        while (segmentStart <= periodEnd)
        {
            var nextAnniversary = terms.StartDate.AddYears(yearIndex + 1);
            var segmentEnd = Dates.Min(periodEnd, nextAnniversary.AddDays(-1));
            segments.Add(new RentSegment(
                segmentStart,
                segmentEnd,
                segmentStart.InclusiveDaysTo(segmentEnd),
                RateForLeaseYear(terms, yearIndex)));
            segmentStart = segmentEnd.AddDays(1);
            yearIndex++;
        }

        var daysInMonth = firstOfMonth.DaysInMonth();
        var amount = Proration.Prorate(segments.Select(s => (s.MonthlyRate, s.Days)), daysInMonth);
        var nominalDueDate = new DateOnly(firstOfMonth.Year, firstOfMonth.Month, Math.Min(terms.PaymentDueDay, daysInMonth));
        var dueDate = Dates.Clamp(nominalDueDate, periodStart, periodEnd);

        return new RentScheduleLine(
            firstOfMonth,
            periodStart,
            periodEnd,
            periodStart.InclusiveDaysTo(periodEnd),
            daysInMonth,
            segments,
            amount,
            dueDate);
    }

    /// <summary>The monthly rate for each lease year the lease covers.</summary>
    public static IReadOnlyList<RentRate> Rates(LeaseTerms terms)
    {
        var rates = new List<RentRate>();
        var rate = terms.MonthlyRent;
        for (var yearIndex = 0; ; yearIndex++)
        {
            var effectiveFrom = terms.StartDate.AddYears(yearIndex);
            if (effectiveFrom > terms.EndDate)
            {
                break;
            }

            if (yearIndex > 0)
            {
                rate = Escalate(rate, terms.AnnualEscalationPercent);
            }

            rates.Add(new RentRate(yearIndex + 1, effectiveFrom, rate));
        }

        return rates;
    }

    /// <summary>The monthly rate in force on <paramref name="date"/>.</summary>
    public static decimal MonthlyRateOn(LeaseTerms terms, DateOnly date) =>
        RateForLeaseYear(terms, LeaseYearIndex(terms.StartDate, date));

    /// <summary>Zero-based lease year containing <paramref name="date"/>: the number of anniversaries on or before it.</summary>
    public static int LeaseYearIndex(DateOnly startDate, DateOnly date)
    {
        if (date <= startDate)
        {
            return 0;
        }

        var years = date.Year - startDate.Year;
        if (startDate.AddYears(years) > date)
        {
            years--;
        }

        return years;
    }

    public static decimal RateForLeaseYear(LeaseTerms terms, int yearIndex)
    {
        var rate = terms.MonthlyRent;
        for (var i = 0; i < yearIndex; i++)
        {
            rate = Escalate(rate, terms.AnnualEscalationPercent);
        }

        return rate;
    }

    private static decimal Escalate(decimal rate, decimal percent) => Money.Round(rate * (1m + (percent / 100m)));
}
