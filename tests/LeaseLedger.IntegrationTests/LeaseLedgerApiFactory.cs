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
/// <param name="settings">Extra configuration, applied after the test defaults (for example <c>Seed:Enabled</c>).</param>
/// <param name="configureServices">Extra service registrations, for example a recording event handler.</param>
public sealed class LeaseLedgerApiFactory(
    IReadOnlyDictionary<string, string?>? settings = null,
    Action<IServiceCollection>? configureServices = null) : WebApplicationFactory<Program>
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
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            configureServices?.Invoke(services);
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

    public static async Task<T> PutAndReadAsync<T>(this HttpClient client, string url, object body)
    {
        using var response = await client.PutAsJsonAsync(url, body, LeaseLedgerApiFactory.Json);
        return await ReadAsync<T>(response, HttpStatusCode.OK);
    }

    /// <summary>Posts and expects a problem response; returns its <c>code</c>.</summary>
    public static Task<string?> PostExpectingProblemAsync(this HttpClient client, string url, object? body, HttpStatusCode expected) =>
        client.SendExpectingProblemAsync(HttpMethod.Post, url, body, expected);

    public static Task<string?> PutExpectingProblemAsync(this HttpClient client, string url, object body, HttpStatusCode expected) =>
        client.SendExpectingProblemAsync(HttpMethod.Put, url, body, expected);

    public static Task<string?> GetExpectingProblemAsync(this HttpClient client, string url, HttpStatusCode expected) =>
        client.SendExpectingProblemAsync(HttpMethod.Get, url, null, expected);

    /// <summary>Sends a request that should fail; returns the problem's <c>code</c> (null if it has none).</summary>
    public static async Task<string?> SendExpectingProblemAsync(this HttpClient client, HttpMethod method, string url, object? body, HttpStatusCode expected)
    {
        using var problem = await client.SendExpectingProblemDocumentAsync(method, url, body, expected);
        return problem.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>Sends a request that should fail and returns the whole problem document.</summary>
    public static async Task<JsonDocument> SendExpectingProblemDocumentAsync(this HttpClient client, HttpMethod method, string url, object? body, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(method, url);
        if (method != HttpMethod.Get)
        {
            request.Content = JsonContent.Create(body, options: LeaseLedgerApiFactory.Json);
        }

        using var response = await client.SendAsync(request);
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {(int)expected} but got {(int)response.StatusCode}: {content}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(content);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected)
    {
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {(int)expected} but got {(int)response.StatusCode}: {content}");
        return JsonSerializer.Deserialize<T>(content, LeaseLedgerApiFactory.Json)
            ?? throw new InvalidOperationException("Empty response body.");
    }
}
