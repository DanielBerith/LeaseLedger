using System.Globalization;
using LeaseLedger.Application;
using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Common;
using LeaseLedger.Infrastructure.Billing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace LeaseLedger.IntegrationTests;

public class BusinessClockTests
{
    [Theory]
    [InlineData("UTC", "2026-01-10")]
    [InlineData("Pacific/Auckland", "2026-01-11")]
    [InlineData("America/Los_Angeles", "2026-01-10")]
    public void Today_is_the_date_in_the_business_time_zone(string zone, string expected)
    {
        // 23:30 UTC on 10 January is already 11 January in New Zealand.
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 10, 23, 30, 0, TimeSpan.Zero));

        var clock = new BusinessClock(time, Options.Create(new BillingOptions { TimeZone = zone }));

        Assert.Equal(DateOnly.Parse(expected, CultureInfo.InvariantCulture), clock.Today);
        Assert.Equal(time.GetUtcNow(), clock.Now);
    }
}

public class BillingOptionsValidatorTests
{
    private readonly BillingOptionsValidator _validator = new();

    [Fact]
    public void The_defaults_are_valid()
    {
        Assert.True(_validator.Validate(null, new BillingOptions()).Succeeded);
        Assert.True(_validator.Validate(null, new BillingOptions { TimeZone = "Europe/London", Currency = "GBP", ExpiryNoticeDays = 0 }).Succeeded);
    }

    [Theory]
    [InlineData("Mars/Olympus_Mons", "USD", 60, "TimeZone")]
    [InlineData("", "USD", 60, "TimeZone")]
    [InlineData("UTC", "usd", 60, "Currency")]
    [InlineData("UTC", "US", 60, "Currency")]
    [InlineData("UTC", "USDX", 60, "Currency")]
    [InlineData("UTC", "USD", -1, "ExpiryNoticeDays")]
    [InlineData("UTC", "USD", 366, "ExpiryNoticeDays")]
    public void Invalid_settings_are_reported_by_name(string zone, string currency, int expiryNoticeDays, string setting)
    {
        var result = _validator.Validate(null, new BillingOptions { TimeZone = zone, Currency = currency, ExpiryNoticeDays = expiryNoticeDays });

        Assert.True(result.Failed);
        Assert.Contains($"Billing:{setting}", result.FailureMessage);
    }

    [Fact]
    public void All_problems_are_reported_together()
    {
        var result = _validator.Validate(null, new BillingOptions { TimeZone = "Nowhere/Special", Currency = "dollars", ExpiryNoticeDays = 1000 });

        Assert.Equal(3, result.Failures!.Count());
    }

    [Fact]
    public void Bad_billing_settings_stop_the_app_with_a_clear_message()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Billing:Currency"] = "dollars" })
            .Build();
        using var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddApplication()
            .BuildServiceProvider();

        var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IBusinessClock>());

        Assert.Contains("Billing:Currency", error.Message);
    }
}

public class DailyBillingScheduleTests
{
    private static readonly TimeOnly TwoAm = new(2, 0);

    [Theory]
    [InlineData("2026-01-10T01:00:00Z", 60)]
    [InlineData("2026-01-10T01:59:00Z", 1)]
    [InlineData("2026-01-10T02:00:00Z", 1440)]
    [InlineData("2026-01-10T03:15:00Z", 1365)]
    public void The_next_run_is_the_next_2am(string now, int expectedMinutes)
    {
        var delay = DailyBillingWorker.DelayUntilNextRun(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture), TimeZoneInfo.Utc, TwoAm);

        Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), delay);
    }

    [Fact]
    public void The_run_time_is_local_to_the_business_time_zone_including_daylight_saving()
    {
        var newYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

        // January (UTC-5): 06:00 UTC is 01:00 local, and 02:00 local is 07:00 UTC.
        Assert.Equal(TimeSpan.FromHours(1),
            DailyBillingWorker.DelayUntilNextRun(new DateTimeOffset(2026, 1, 10, 6, 0, 0, TimeSpan.Zero), newYork, TwoAm));

        // 9 March 2026 is daylight time (UTC-4): 05:00 UTC is 01:00 local, and 02:00 local is 06:00 UTC.
        Assert.Equal(TimeSpan.FromHours(1),
            DailyBillingWorker.DelayUntilNextRun(new DateTimeOffset(2026, 3, 9, 5, 0, 0, TimeSpan.Zero), newYork, TwoAm));
    }
}
