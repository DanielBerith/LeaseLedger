namespace LeaseLedger.Application.Abstractions;

/// <summary>"Now" and "today" for the business. Today is the date in the configured business time zone.</summary>
public interface IBusinessClock
{
    DateTimeOffset Now { get; }

    DateOnly Today { get; }

    TimeZoneInfo TimeZone { get; }
}
