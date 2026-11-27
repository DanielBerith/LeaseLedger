namespace LeaseLedger.Domain.Common;

public static class Dates
{
    public static DateOnly FirstOfMonth(this DateOnly date) => new(date.Year, date.Month, 1);

    public static DateOnly LastOfMonth(this DateOnly date) => new(date.Year, date.Month, date.DaysInMonth());

    public static int DaysInMonth(this DateOnly date) => DateTime.DaysInMonth(date.Year, date.Month);

    /// <summary>Number of days from <paramref name="from"/> to <paramref name="to"/>, counting both ends.</summary>
    public static int InclusiveDaysTo(this DateOnly from, DateOnly to) => to.DayNumber - from.DayNumber + 1;

    /// <summary>Whole days from <paramref name="from"/> until <paramref name="to"/> (negative if <paramref name="to"/> is earlier).</summary>
    public static int DaysUntil(this DateOnly from, DateOnly to) => to.DayNumber - from.DayNumber;

    public static DateOnly Min(DateOnly a, DateOnly b) => a <= b ? a : b;

    public static DateOnly Max(DateOnly a, DateOnly b) => a >= b ? a : b;

    public static DateOnly Clamp(DateOnly value, DateOnly min, DateOnly max) => Max(min, Min(value, max));
}
