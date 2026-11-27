using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace LeaseLedger.IntegrationTests;

/// <summary>
/// Runs the real API in memory against a fresh SQLite file (created through the real migrations),
/// with a controllable clock. Seeding and the background job are switched off; tests trigger
/// billing through the API instead.
/// </summary>
public sealed class LeaseLedgerApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"leaseledger-tests-{Guid.NewGuid():N}.db");

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 1, 10, 9, 0, 0, TimeSpan.Zero));

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public void SetToday(int year, int month, int day) =>
        Clock.SetUtcNow(new DateTimeOffset(year, month, day, 9, 0, 0, TimeSpan.Zero));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:LeaseLedger", $"Data Source={_databasePath}");
        builder.UseSetting("Seed:Enabled", "false");
        builder.UseSetting("BillingJob:Enabled", "false");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _databasePath, _databasePath + "-wal", _databasePath + "-shm" })
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
                // Best effort: a leftover temp file is harmless.
            }
        }
    }
}

internal static class HttpClientExtensions
{
    public static async Task<T> PostAndReadAsync<T>(this HttpClient client, string url, object? body, HttpStatusCode expected)
    {
        using var response = await client.PostAsJsonAsync(url, body, LeaseLedgerApiFactory.Json);
        return await ReadAsync<T>(response, expected);
    }

    public static async Task<T> GetAndReadAsync<T>(this HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        return await ReadAsync<T>(response, HttpStatusCode.OK);
    }

    /// <summary>Posts and expects a problem response; returns its <c>code</c>.</summary>
    public static async Task<string?> PostExpectingProblemAsync(this HttpClient client, string url, object? body, HttpStatusCode expected)
    {
        using var response = await client.PostAsJsonAsync(url, body, LeaseLedgerApiFactory.Json);
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {(int)expected} but got {(int)response.StatusCode}: {content}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(content);
        return problem.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected)
    {
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {(int)expected} but got {(int)response.StatusCode}: {content}");
        return JsonSerializer.Deserialize<T>(content, LeaseLedgerApiFactory.Json)
            ?? throw new InvalidOperationException("Empty response body.");
    }
}
