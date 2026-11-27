using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Billing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LeaseLedger.Infrastructure.Billing;

public sealed class BillingJobOptions
{
    public const string SectionName = "BillingJob";

    public bool Enabled { get; set; } = true;

    /// <summary>Also run when the app starts, so a restart never leaves a day unbilled.</summary>
    public bool RunOnStartup { get; set; } = true;

    /// <summary>Time of day, in the business time zone, for the daily run.</summary>
    public TimeOnly RunAtLocalTime { get; set; } = new(2, 0);
}

/// <summary>
/// Runs billing once a day (and on startup). Billing is idempotent, so extra or overlapping
/// runs, including from several app instances, never charge a month twice.
/// </summary>
internal sealed class DailyBillingWorker(
    IBillingRunner billingRunner,
    IBusinessClock clock,
    TimeProvider timeProvider,
    IOptions<BillingJobOptions> options,
    ILogger<DailyBillingWorker> logger) : BackgroundService
{
    public const string Actor = "system:billing-job";

    public static TimeSpan DelayUntilNextRun(DateTimeOffset utcNow, TimeZoneInfo zone, TimeOnly runAt)
    {
        var localNow = TimeZoneInfo.ConvertTime(utcNow, zone);
        var nextLocal = localNow.Date + runAt.ToTimeSpan();
        if (nextLocal <= localNow.DateTime)
        {
            nextLocal = nextLocal.AddDays(1);
        }

        var nextUtc = new DateTimeOffset(nextLocal, zone.GetUtcOffset(nextLocal));
        var delay = nextUtc - utcNow;
        return delay > TimeSpan.Zero ? delay : TimeSpan.FromMinutes(1);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            logger.LogInformation("Daily billing job is disabled.");
            return;
        }

        if (settings.RunOnStartup)
        {
            await RunOnceAsync(stoppingToken);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = DelayUntilNextRun(timeProvider.GetUtcNow(), clock.TimeZone, settings.RunAtLocalTime);
            logger.LogInformation("Next billing run in {Delay}.", delay);
            try
            {
                await Task.Delay(delay, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            await RunOnceAsync(stoppingToken);
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await billingRunner.RunAsync(Actor, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Billing run failed.");
        }
    }
}
