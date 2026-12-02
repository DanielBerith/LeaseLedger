using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Audit;
using LeaseLedger.Application.Billing;
using LeaseLedger.Application.Common;
using LeaseLedger.Application.Leases;
using LeaseLedger.Application.Payments;
using LeaseLedger.Application.Portfolio;
using LeaseLedger.Application.Renters;
using LeaseLedger.Application.Reporting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace LeaseLedger.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<BillingOptions>().BindConfiguration(BillingOptions.SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<BillingOptions>, BillingOptionsValidator>();
        services.AddSingleton<IBusinessClock, BusinessClock>();
        services.AddScoped<ActorContext>();

        services.AddScoped<PropertyService>();
        services.AddScoped<UnitService>();
        services.AddScoped<RenterService>();
        services.AddScoped<LeaseService>();
        services.AddScoped<PaymentService>();
        services.AddScoped<LedgerReportService>();
        services.AddScoped<AuditService>();
        services.AddScoped<BillingService>();
        services.AddSingleton<IBillingRunner, BillingRunner>();

        return services;
    }
}
