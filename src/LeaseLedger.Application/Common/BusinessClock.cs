using LeaseLedger.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace LeaseLedger.Application.Common;

public sealed class BusinessClock(TimeProvider timeProvider, IOptions<BillingOptions> options) : IBusinessClock
{
    public TimeZoneInfo TimeZone { get; } = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZone);

    public DateTimeOffset Now => timeProvider.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), TimeZone).DateTime);
}
