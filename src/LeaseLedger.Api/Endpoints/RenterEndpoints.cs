using LeaseLedger.Application.Renters;

namespace LeaseLedger.Api.Endpoints;

public static class RenterEndpoints
{
    public static IEndpointRouteBuilder MapRenterEndpoints(this IEndpointRouteBuilder app)
    {
        var renters = app.MapGroup("/api/renters").WithTags("Renters");

        renters.MapGet("/", async (string? search, RenterService service, CancellationToken ct) =>
                TypedResults.Ok(await service.ListAsync(search, ct)))
            .WithSummary("List renters, optionally filtered by name, email or phone");

        renters.MapGet("/{id:guid}", async (Guid id, RenterService service, CancellationToken ct) =>
                TypedResults.Ok(await service.GetAsync(id, ct)))
            .WithSummary("Get a renter");

        renters.MapPost("/", async (RenterRequest request, RenterService service, CancellationToken ct) =>
            {
                var renter = await service.CreateAsync(request, ct);
                return TypedResults.Created($"/api/renters/{renter.Id}", renter);
            })
            .WithSummary("Create a renter");

        renters.MapPut("/{id:guid}", async (Guid id, RenterRequest request, RenterService service, CancellationToken ct) =>
                TypedResults.Ok(await service.UpdateAsync(id, request, ct)))
            .WithSummary("Edit a renter");

        return app;
    }
}
