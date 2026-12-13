using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WorkNest.Application.Billing;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace WorkNest.IntegrationTests;

/// <summary>
/// Boots the API against a throwaway PostgreSQL database (one per fixture, dropped afterwards).
/// The server comes from WN_TEST_DB, e.g. "Host=localhost;Username=...;Password=..." (needs CREATEDB).
/// </summary>
public sealed class TestApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _dbName = $"wn_it_{Guid.NewGuid():N}";
    private readonly string _adminConnection =
        Environment.GetEnvironmentVariable("WN_TEST_DB")
        ?? throw new InvalidOperationException("Set WN_TEST_DB to a PostgreSQL connection string that may create databases.");

    public string ConnectionString => new NpgsqlConnectionStringBuilder(_adminConnection) { Database = _dbName }.ConnectionString;

    public int AuthPermitPerMinute { get; init; } = 1000;
    public int ApiPermitPerMinute { get; init; } = 100_000;

    public const string WebhookSecret = "whsec_test_only_secret";

    /// <summary>Stands in for Stripe so checkout, portal and seat updates can be asserted without a network.</summary>
    public FakeBillingGateway Billing { get; } = new();

    public async Task InitializeAsync() => await ExecuteAdminAsync($"CREATE DATABASE \"{_dbName}\"");

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await ExecuteAdminAsync($"DROP DATABASE IF EXISTS \"{_dbName}\" WITH (FORCE)");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var cs = new NpgsqlConnectionStringBuilder(_adminConnection) { Database = _dbName }.ConnectionString;
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", cs);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Billing:WebhookSecret", WebhookSecret);
        builder.UseSetting("Billing:Prices:Pro", "price_pro");
        builder.UseSetting("Billing:Prices:Business", "price_business");
        builder.ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<IBillingGateway>(Billing)));
        builder.UseSetting("RateLimiting:ApiPermitPerMinute", ApiPermitPerMinute.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:AuthPermitPerMinute", AuthPermitPerMinute.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public ApiClient NewClient() => new(CreateClient());

    private int _seq;

    /// <summary>Registers, confirms through the dev mailbox and signs in a fresh user.</summary>
    public async Task<ApiClient> NewUserAsync(string? name = null)
    {
        var n = Interlocked.Increment(ref _seq);
        var email = $"user{n}-{Guid.NewGuid():N}"[..24] + "@example.test";
        var client = NewClient();
        client.Email = email;
        const string Password = "Correct-Horse-Battery-1";
        client.Password = Password;
        (await client.PostAsync("/api/v1/auth/register", new { email, password = Password, displayName = name ?? $"User {n}" })).EnsureSuccessStatusCode();
        var link = await client.LastLinkAsync(email, "confirm-email");
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(link).Query);
        (await client.PostAsync("/api/v1/auth/confirm-email", new { userId = query["userId"], token = query["token"] })).EnsureSuccessStatusCode();
        (await client.PostAsync("/api/v1/auth/login", new { email, password = Password })).EnsureSuccessStatusCode();
        return client;
    }

    private async Task ExecuteAdminAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(_adminConnection) { Database = "postgres" }.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}

/// <summary>HTTP client that behaves like the SPA: cookie session plus CSRF header handling.</summary>
public sealed partial class ApiClient(HttpClient http)
{
    private string? _csrf;
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public Guid UserId { get; set; }

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body = null, bool withCsrf = true)
    {
        if (withCsrf && method != HttpMethod.Get && _csrf is null)
        {
            await RefreshCsrfAsync();
        }

        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (withCsrf && _csrf is not null)
        {
            request.Headers.Add("X-XSRF-TOKEN", _csrf);
        }

        var response = await http.SendAsync(request);
        if (url.Contains("/auth/login", StringComparison.Ordinal) || url.Contains("/auth/logout", StringComparison.Ordinal))
        {
            _csrf = null; // antiforgery tokens are bound to the identity
        }

        return response;
    }

    public Task<HttpResponseMessage> GetAsync(string url) => SendAsync(HttpMethod.Get, url);
    public Task<HttpResponseMessage> PostAsync(string url, object? body = null, bool withCsrf = true) => SendAsync(HttpMethod.Post, url, body, withCsrf);
    public Task<HttpResponseMessage> PatchAsync(string url, object body) => SendAsync(HttpMethod.Patch, url, body);
    public Task<HttpResponseMessage> PutAsync(string url, object? body = null) => SendAsync(HttpMethod.Put, url, body);
    public Task<HttpResponseMessage> DeleteAsync(string url) => SendAsync(HttpMethod.Delete, url);

    public async Task RefreshCsrfAsync()
    {
        var json = await http.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        _csrf = json.GetProperty("token").GetString();
    }

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        return string.IsNullOrEmpty(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    public async Task<JsonElement> GetJsonAsync(string url)
    {
        var response = await GetAsync(url);
        Assert.True(response.IsSuccessStatusCode, $"GET {url} -> {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return await JsonAsync(response);
    }

    public async Task<JsonElement> PostJsonAsync(string url, object? body)
    {
        var response = await PostAsync(url, body);
        Assert.True(response.IsSuccessStatusCode, $"POST {url} -> {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return await JsonAsync(response);
    }

    /// <summary>Returns the most recent link containing <paramref name="marker"/> sent to <paramref name="email"/>.</summary>
    public async Task<string> LastLinkAsync(string email, string marker)
    {
        var mails = await http.GetFromJsonAsync<JsonElement>($"/api/v1/dev/mailbox?to={Uri.EscapeDataString(email)}");
        foreach (var mail in mails.EnumerateArray())
        {
            var match = LinkPattern().Match(mail.GetProperty("body").GetString()!);
            if (match.Success && match.Value.Contains(marker, StringComparison.Ordinal))
            {
                return match.Value;
            }
        }

        throw new InvalidOperationException($"No '{marker}' email for {email}.");
    }

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex LinkPattern();
}


public sealed class FakeBillingGateway : IBillingGateway
{
    public bool Configured { get; set; } = true;
    public bool IsConfigured => Configured;
    public List<CheckoutRequest> Checkouts { get; } = [];
    public List<(string Subscription, int Seats)> SeatUpdates { get; } = [];
    public bool FailSeatUpdates { get; set; }

    public Task<string> CreateCheckoutSessionAsync(CheckoutRequest request, CancellationToken ct)
    {
        Checkouts.Add(request);
        return Task.FromResult($"https://checkout.test/session/{request.Plan}");
    }

    public Task<string> CreatePortalSessionAsync(string customerId, string returnUrl, CancellationToken ct) =>
        Task.FromResult($"https://portal.test/{customerId}");

    public Task UpdateSeatsAsync(string subscriptionId, int seats, CancellationToken ct)
    {
        if (FailSeatUpdates)
        {
            throw new InvalidOperationException("stripe down");
        }

        SeatUpdates.Add((subscriptionId, seats));
        return Task.CompletedTask;
    }
}
