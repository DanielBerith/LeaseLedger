using LeaseLedger.Application.Portfolio;
using LeaseLedger.Domain.Portfolio;

namespace LeaseLedger.Api.Endpoints;

public static class PortfolioEndpoints
{
    public static IEndpointRouteBuilder MapPropertyEndpoints(this IEndpointRouteBuilder app)
    {
        var properties = app.MapGroup("/api/properties").WithTags("Properties");

        properties.MapGet("/", async (PropertyService service, CancellationToken ct) =>
                TypedResults.Ok(await service.ListAsync(ct)))
            .WithSummary("List properties with unit and occupancy counts");

        properties.MapGet("/{id:guid}", async (Guid id, PropertyService service, CancellationToken ct) =>
                TypedResults.Ok(await service.GetAsync(id, ct)))
            .WithSummary("Get a property with its units");

        properties.MapPost("/", async (PropertyRequest request, PropertyService service, CancellationToken ct) =>
            {
                var property = await service.CreateAsync(request, ct);
                return TypedResults.Created($"/api/properties/{property.Id}", property);
            })
            .WithSummary("Create a property");

        properties.MapPut("/{id:guid}", async (Guid id, PropertyRequest request, PropertyService service, CancellationToken ct) =>
                TypedResults.Ok(await service.UpdateAsync(id, request, ct)))
            .WithSummary("Edit a property");

        properties.MapGet("/{propertyId:guid}/units", async (Guid propertyId, Occupancy? occupancy, UnitService service, CancellationToken ct) =>
                TypedResults.Ok(await service.ListAsync(propertyId, occupancy, ct)))
            .WithSummary("List a property's units, optionally only Vacant or Occupied ones");

        properties.MapPost("/{propertyId:guid}/units", async (Guid propertyId, UnitRequest request, UnitService service, CancellationToken ct) =>
            {
                var unit = await service.AddAsync(propertyId, request, ct);
                return TypedResults.Created($"/api/units/{unit.Id}", unit);
            })
            .WithSummary("Add a unit to a property");

        return app;
    }

    public static IEndpointRouteBuilder MapUnitEndpoints(this IEndpointRouteBuilder app)
    {
        var units = app.MapGroup("/api/units").WithTags("Units");

        units.MapGet("/{id:guid}", async (Guid id, UnitService service, CancellationToken ct) =>
                TypedResults.Ok(await service.GetAsync(id, ct)))
            .WithSummary("Get a unit, including whether it is Vacant or Occupied today");

        units.MapPut("/{id:guid}", async (Guid id, UnitRequest request, UnitService service, CancellationToken ct) =>
                TypedResults.Ok(await service.UpdateAsync(id, request, ct)))
            .WithSummary("Edit a unit");

        return app;
    }
}
