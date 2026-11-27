using LeaseLedger.Application.Billing;
using LeaseLedger.Application.Common;
using LeaseLedger.Application.Reporting;

namespace LeaseLedger.Api.Endpoints;

public static class OperationsEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/arrears", async (Guid? propertyId, int? minDaysOverdue, LedgerReportService service, CancellationToken ct) =>
                TypedResults.Ok(await service.GetArrearsAsync(propertyId, minDaysOverdue, ct)))
            .WithTags("Reports")
            .WithSummary("Leases with overdue charges, with the amount and days overdue");

        return app;
    }

    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder app)
    {
        // The daily job calls the same runner. Running it again the same day is harmless.
        // Restrict this to an operator role once user accounts exist.
        app.MapPost("/api/billing/run", async (IBillingRunner runner, CancellationToken ct) =>
                TypedResults.Ok(await runner.RunAsync(ActorContext.Api, ct)))
            .WithTags("Billing")
            .WithSummary("Run today's billing now (raise due rent charges, update arrears, end finished leases)");

        return app;
    }
}
