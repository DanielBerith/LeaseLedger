using LeaseLedger.Application.Audit;
using LeaseLedger.Application.Leases;
using LeaseLedger.Application.Payments;
using LeaseLedger.Application.Reporting;

namespace LeaseLedger.Api.Endpoints;

public static class LeaseEndpoints
{
    public static IEndpointRouteBuilder MapLeaseEndpoints(this IEndpointRouteBuilder app)
    {
        var leases = app.MapGroup("/api/leases").WithTags("Leases");

        leases.MapGet("/", async ([AsParameters] LeaseListQuery query, LeaseService service, CancellationToken ct) =>
                TypedResults.Ok(await service.ListAsync(query, ct)))
            .WithSummary("List leases, filtered by status, property, unit, renter or search text, with paging");

        leases.MapGet("/{id:guid}", async (Guid id, LeaseService service, CancellationToken ct) =>
                TypedResults.Ok(await service.GetAsync(id, ct)))
            .WithSummary("Get a lease");

        leases.MapPost("/", async (LeaseRequest request, LeaseService service, CancellationToken ct) =>
            {
                var lease = await service.CreateAsync(request, ct);
                return TypedResults.Created($"/api/leases/{lease.Id}", lease);
            })
            .WithSummary("Create a lease as a Draft");

        leases.MapPut("/{id:guid}", async (Guid id, LeaseRequest request, LeaseService service, CancellationToken ct) =>
                TypedResults.Ok(await service.UpdateAsync(id, request, ct)))
            .WithSummary("Edit a lease (all terms while Draft; only due day and notes once Active)");

        leases.MapPost("/{id:guid}/activate", async (Guid id, LeaseService service, CancellationToken ct) =>
                TypedResults.Ok(await service.ActivateAsync(id, ct)))
            .WithSummary("Activate a Draft lease and charge the current month");

        leases.MapPost("/{id:guid}/terminate", async (Guid id, TerminateLeaseRequest request, LeaseService service, CancellationToken ct) =>
                TypedResults.Ok(await service.TerminateAsync(id, request, ct)))
            .WithSummary("Terminate an Active lease early, with a reason");

        leases.MapGet("/{id:guid}/rent-schedule", async (Guid id, LeaseService service, CancellationToken ct) =>
                TypedResults.Ok(await service.GetRentScheduleAsync(id, ct)))
            .WithSummary("Rent for each month of the lease, with escalation on each anniversary");

        leases.MapGet("/{id:guid}/statement", async (Guid id, LedgerReportService service, CancellationToken ct) =>
                TypedResults.Ok(await service.GetStatementAsync(id, ct)))
            .WithSummary("Charges, payments and running balance");

        leases.MapGet("/{id:guid}/audit", async (Guid id, AuditService service, CancellationToken ct) =>
                TypedResults.Ok(await service.ListForLeaseAsync(id, ct)))
            .WithSummary("Audit trail for the lease, its charges and its payments");

        leases.MapGet("/expiring", async (LedgerReportService service, CancellationToken ct, int days = 30) =>
                TypedResults.Ok(await service.GetExpiringAsync(days, ct)))
            .WithSummary("Active leases ending within the next N days");

        return app;
    }

    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var payments = app.MapGroup("/api/leases/{leaseId:guid}/payments").WithTags("Payments");

        payments.MapPost("/", async (Guid leaseId, RecordPaymentRequest request, PaymentService service, CancellationToken ct) =>
            {
                var payment = await service.RecordAsync(leaseId, request, ct);
                return TypedResults.Created($"/api/leases/{leaseId}/payments/{payment.Id}", payment);
            })
            .WithSummary("Record a payment; it is allocated to the oldest unpaid charges first and any excess is kept as credit");

        payments.MapGet("/{paymentId:guid}", async (Guid leaseId, Guid paymentId, PaymentService service, CancellationToken ct) =>
                TypedResults.Ok(await service.GetAsync(leaseId, paymentId, ct)))
            .WithSummary("Get one payment and how it was allocated");

        payments.MapGet("/", async (Guid leaseId, PaymentService service, CancellationToken ct) =>
                TypedResults.Ok(await service.ListAsync(leaseId, ct)))
            .WithSummary("List a lease's payments and how each was allocated");

        return app;
    }
}
