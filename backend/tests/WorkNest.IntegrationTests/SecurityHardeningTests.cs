using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WorkNest.IntegrationTests;

/// <summary>A cookie-handling-free client so a test can copy a session cookie and replay it, as an attacker would.</summary>
internal sealed class RawSession(HttpClient http)
{
    private readonly Dictionary<string, string> _cookies = [];
    private string? _csrf;

    public RawSession Clone() { var c = new RawSession(http); foreach (var kv in _cookies) c._cookies[kv.Key] = kv.Value; return c; }

    private void Absorb(HttpResponseMessage r)
    {
        if (!r.Headers.TryGetValues("Set-Cookie", out var values)) return;
        foreach (var v in values)
        {
            var pair = v.Split(';')[0].Split('=', 2);
            if (v.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase)) _cookies.Remove(pair[0]);
            else _cookies[pair[0]] = pair[1];
        }
    }

    public async Task<HttpResponseMessage> SendAsync(HttpMethod m, string url, object? body = null, bool csrf = true)
    {
        if (csrf && m != HttpMethod.Get)
        {
            var t = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/csrf");
            if (_cookies.Count > 0) t.Headers.Add("Cookie", string.Join("; ", _cookies.Select(kv => $"{kv.Key}={kv.Value}")));
            var tr = await http.SendAsync(t); Absorb(tr);
            _csrf = (await tr.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        }

        var req = new HttpRequestMessage(m, url) { Content = body is null ? null : JsonContent.Create(body) };
        if (_cookies.Count > 0) req.Headers.Add("Cookie", string.Join("; ", _cookies.Select(kv => $"{kv.Key}={kv.Value}")));
        if (csrf && m != HttpMethod.Get) req.Headers.Add("X-XSRF-TOKEN", _csrf);
        var r = await http.SendAsync(req); Absorb(r); return r;
    }
}

public sealed class SecurityHardeningTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public SecurityHardeningTests(TestApp app) => _app = app;

    private HttpClient Raw(TestApp? app = null) => (app ?? _app).CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    private async Task<(RawSession Session, string Email)> SignedInAsync()
    {
        var user = await _app.NewUserAsync();
        var s = new RawSession(Raw());
        (await s.SendAsync(HttpMethod.Post, "/api/v1/auth/login", new { email = user.Email, password = user.Password })).EnsureSuccessStatusCode();
        return (s, user.Email);
    }

    [Fact]
    public async Task Logout_revokes_a_session_cookie_that_was_copied_beforehand()
    {
        var (session, _) = await SignedInAsync();
        var stolen = session.Clone();
        Assert.Equal(HttpStatusCode.OK, (await stolen.SendAsync(HttpMethod.Get, "/api/v1/auth/me")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await session.SendAsync(HttpMethod.Post, "/api/v1/auth/logout")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await stolen.SendAsync(HttpMethod.Get, "/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Changing_the_password_keeps_this_session_and_ends_others()
    {
        var (session, _) = await SignedInAsync();
        var other = session.Clone();
        var change = await session.SendAsync(HttpMethod.Post, "/api/v1/auth/change-password", new { currentPassword = "Correct-Horse-Battery-1", newPassword = "Another-Strong-Pass-22" });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await session.SendAsync(HttpMethod.Get, "/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.SendAsync(HttpMethod.Get, "/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task A_forged_session_cookie_is_refused()
    {
        var response = await Raw().SendAsync(new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me") { Headers = { { "Cookie", "wn_session=" + new string('A', 300) } } });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Malformed_input_is_a_client_error_never_a_server_error()
    {
        var owner = await _app.NewUserAsync();
        var ws = (await owner.PostJsonAsync("/api/v1/workspaces", new { name = "Input Co" })).GetProperty("id").GetGuid();
        var project = (await owner.PostJsonAsync($"/api/v1/workspaces/{ws}/projects", new { key = "INP", name = "Input" })).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync($"/api/v1/workspaces/{ws}/invitations", new { email = "a@b.test", role = "SuperAdmin" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync($"/api/v1/workspaces/{ws}/projects/{project}/items", new { type = "Nope", title = "x", priority = "Low" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync($"/api/v1/workspaces/{ws}/projects/{project}/items", new { type = "Task", title = "nul\u0000byte", priority = "Low" })).StatusCode);
    }

    [Fact]
    public async Task Oversized_request_bodies_are_refused_with_413()
    {
        var owner = await _app.NewUserAsync();
        var ws = (await owner.PostJsonAsync("/api/v1/workspaces", new { name = "Big Co" })).GetProperty("id").GetGuid();
        await owner.RefreshCsrfAsync();
        var big = new string('a', 2 * 1024 * 1024);
        var response = await owner.SendAsync(HttpMethod.Patch, $"/api/v1/workspaces/{ws}", new { name = big });
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Responses_carry_hardening_headers_and_no_server_banner()
    {
        var response = await _app.NewClient().GetAsync("/api/v1/auth/csrf");
        var h = response.Headers;
        Assert.Equal("default-src 'none'; frame-ancestors 'none'", h.GetValues("Content-Security-Policy").Single());
        Assert.True(h.Contains("Permissions-Policy"));
        Assert.Equal("same-origin", h.GetValues("Cross-Origin-Opener-Policy").Single());
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        Assert.False(h.Contains("Server"));
    }

    [Fact]
    public async Task Repeated_password_reset_requests_for_one_address_send_a_bounded_number_of_emails()
    {
        var user = await _app.NewUserAsync();
        var anon = _app.NewClient();
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await anon.PostAsync("/api/v1/auth/forgot-password", new { email = user.Email })).StatusCode);
        }

        var mails = await anon.GetJsonAsync($"/api/v1/dev/mailbox?to={Uri.EscapeDataString(user.Email)}");
        Assert.Equal(3, mails.EnumerateArray().Count(m => m.GetProperty("subject").GetString()!.Contains("Reset", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task The_general_api_limit_returns_429_once_exceeded()
    {
        var app = new TestApp { ApiPermitPerMinute = 5 };
        await app.InitializeAsync();
        await using var _ = app;
        var c = app.NewClient();
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 8; i++) codes.Add((await c.GetAsync("/api/v1/auth/csrf")).StatusCode);
        Assert.Contains(HttpStatusCode.TooManyRequests, codes);
        Assert.Equal(HttpStatusCode.OK, codes[0]);
    }

    [Fact]
    public async Task A_spoofed_forwarded_for_header_does_not_dodge_the_login_limit()
    {
        var app = new TestApp { AuthPermitPerMinute = 3 };
        await app.InitializeAsync();
        await using var _ = app;
        var http = Raw(app);
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = new StringContent("{\"email\":\"x@example.test\",\"password\":\"Wrong-Pass-12345\"}", Encoding.UTF8, "application/json") };
            req.Headers.Add("X-Forwarded-For", $"203.0.113.{i + 1}");
            codes.Add((await SendWithCsrfAsync(http, req)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, codes[^1]);
    }

    private static async Task<HttpResponseMessage> SendWithCsrfAsync(HttpClient http, HttpRequestMessage req)
    {
        var tr = await http.GetAsync("/api/v1/auth/csrf");
        var cookie = string.Join("; ", tr.Headers.GetValues("Set-Cookie").Select(v => v.Split(';')[0]));
        var token = (await tr.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        req.Headers.Add("Cookie", cookie);
        req.Headers.Add("X-XSRF-TOKEN", token);
        return await http.SendAsync(req);
    }
}
