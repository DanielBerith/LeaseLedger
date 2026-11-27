using System.Text.Json.Serialization;
using LeaseLedger.Api.Endpoints;
using LeaseLedger.Api.ErrorHandling;
using LeaseLedger.Application;
using LeaseLedger.Infrastructure;
using LeaseLedger.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

await app.Services.InitializeDatabaseAsync();

app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" })).WithTags("Health");
app.MapPropertyEndpoints();
app.MapUnitEndpoints();
app.MapRenterEndpoints();
app.MapLeaseEndpoints();
app.MapPaymentEndpoints();
app.MapReportEndpoints();
app.MapBillingEndpoints();

await app.RunAsync();

/// <summary>Exposed for WebApplicationFactory in the integration tests.</summary>
public partial class Program;
