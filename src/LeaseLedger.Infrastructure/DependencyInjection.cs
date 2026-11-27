using LeaseLedger.Application.Abstractions;
using LeaseLedger.Infrastructure.Billing;
using LeaseLedger.Infrastructure.Events;
using LeaseLedger.Infrastructure.Persistence;
using LeaseLedger.Infrastructure.Seeding;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LeaseLedger.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "LeaseLedger";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddOptions<DatabaseOptions>().BindConfiguration(DatabaseOptions.SectionName);
        services.AddOptions<SeedOptions>().BindConfiguration(SeedOptions.SectionName);
        services.AddOptions<BillingJobOptions>().BindConfiguration(BillingJobOptions.SectionName);

        services.AddDbContext<LeaseLedgerDbContext>((provider, options) =>
        {
            var connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");
            var contentRoot = provider.GetRequiredService<IHostEnvironment>().ContentRootPath;
            options.UseSqlite(ResolveRelativeDataSource(connectionString, contentRoot));
        });
        services.AddScoped<ILeaseLedgerDbContext>(provider => provider.GetRequiredService<LeaseLedgerDbContext>());
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddScoped<DemoDataSeeder>();
        services.AddHostedService<DailyBillingWorker>();

        return services;
    }

    /// <summary>A relative SQLite file path is resolved against the content root, so the database lands in the same place however the app is started.</summary>
    private static string ResolveRelativeDataSource(string connectionString, string contentRoot)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString);
        var dataSource = builder.DataSource;
        if (!string.IsNullOrEmpty(dataSource)
            && dataSource != ":memory:"
            && !dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            && !Path.IsPathRooted(dataSource))
        {
            builder.DataSource = Path.Combine(contentRoot, dataSource);
        }

        return builder.ToString();
    }
}
