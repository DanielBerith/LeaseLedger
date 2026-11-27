using LeaseLedger.Domain.Common;

namespace LeaseLedger.Domain.Rent;

/// <summary>
/// Prorates a monthly amount by days: amount × days billed ÷ days in that calendar month,
/// rounded once to two decimal places. A full month is always the exact monthly amount.
/// </summary>
public static class Proration
{
    /// <summary>The share of <paramref name="monthlyAmount"/> for an inclusive date range within one calendar month.</summary>
    public static decimal Prorate(decimal monthlyAmount, DateOnly from, DateOnly to)
    {
        if (to < from)
        {
            return 0m;
        }

        if (from.Year != to.Year || from.Month != to.Month)
        {
            throw new ArgumentException("Proration works within a single calendar month.", nameof(to));
        }

        return Prorate([(monthlyAmount, from.InclusiveDaysTo(to))], from.DaysInMonth());
    }

    /// <summary>
    /// Prorates a month made of several parts billed at different monthly rates, for example a month
    /// in which the rent escalates on the anniversary date. Parts are summed before rounding, so the
    /// month is rounded once rather than once per part.
    /// </summary>
    public static decimal Prorate(IEnumerable<(decimal MonthlyRate, int Days)> parts, int daysInMonth)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(daysInMonth, 28);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(daysInMonth, 31);

        var list = parts.ToList();
        if (list.Any(p => p.Days < 0) || list.Sum(p => p.Days) > daysInMonth)
        {
            throw new ArgumentException("Parts must have non-negative days that fit inside the month.", nameof(parts));
        }

        if (list.Count == 1 && list[0].Days == daysInMonth)
        {
            return Money.Round(list[0].MonthlyRate);
        }

        var weighted = list.Sum(p => p.MonthlyRate * p.Days);
        return Money.Round(weighted / daysInMonth);
    }
}
