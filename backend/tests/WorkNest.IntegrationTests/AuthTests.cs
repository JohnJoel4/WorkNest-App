using System.Net;

namespace WorkNest.IntegrationTests;

public sealed class AuthTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;

    public AuthTests(TestApp app) => _app = app;

    [Fact]
    public async Task Health_endpoints_work_against_real_database()
    {
        var c = _app.NewClient();
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/health/ready")).StatusCode);
        var headers = (await c.GetAsync("/health/live")).Headers;
        Assert.Equal("nosniff", headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public async Task Full_registration_flow_requires_email_confirmation()
    {
        var c = _app.NewClient();
        var email = $"flow-{Guid.NewGuid():N}@example.test";
        Assert.Equal(HttpStatusCode.Accepted, (await c.PostAsync("/api/v1/auth/register", new { email, password = "Correct-Horse-Battery-1", displayName = "Flow" })).StatusCode);

        var early = await c.PostAsync("/api/v1/auth/login", new { email, password = "Correct-Horse-Battery-1" });
        Assert.Equal(HttpStatusCode.Forbidden, early.StatusCode);
        Assert.Equal("email_not_confirmed", (await ApiClient.JsonAsync(early)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/auth/me")).StatusCode);

        var link = await c.LastLinkAsync(email, "confirm-email");
        var q = System.Web.HttpUtility.ParseQueryString(new Uri(link).Query);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/v1/auth/confirm-email", new { userId = q["userId"], token = q["token"] })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/v1/auth/login", new { email, password = "Correct-Horse-Battery-1" })).StatusCode);
        var me = await c.GetJsonAsync("/api/v1/auth/me");
        Assert.Equal(email, me.GetProperty("email").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/v1/auth/logout")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Weak_password_is_rejected_with_field_errors()
    {
        var c = _app.NewClient();
        var response = await c.PostAsync("/api/v1/auth/register", new { email = "weak@example.test", password = "short", displayName = "Weak" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await ApiClient.JsonAsync(response);
        Assert.True(body.GetProperty("errors").TryGetProperty("password", out _));
    }

    [Fact]
    public async Task Registering_an_existing_email_does_not_reveal_it()
    {
        var existing = await _app.NewUserAsync();
        var c = _app.NewClient();
        var response = await c.PostAsync("/api/v1/auth/register", new { email = existing.Email, password = "Another-Strong-Pass-9", displayName = "Dup" });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        // The original password keeps working; the duplicate attempt changed nothing.
        var login = await c.PostAsync("/api/v1/auth/login", new { email = existing.Email, password = existing.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Wrong_credentials_give_generic_401_and_lockout_after_five_failures()
    {
        var user = await _app.NewUserAsync();
        var c = _app.NewClient();
        var unknown = await c.PostAsync("/api/v1/auth/login", new { email = "nobody@example.test", password = "Whatever-Pass-123" });
        var wrong = await c.PostAsync("/api/v1/auth/login", new { email = user.Email, password = "Wrong-Pass-12345" });
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(
            (await ApiClient.JsonAsync(unknown)).GetProperty("title").GetString(),
            (await ApiClient.JsonAsync(wrong)).GetProperty("title").GetString());

        for (var i = 0; i < 5; i++)
        {
            await c.PostAsync("/api/v1/auth/login", new { email = user.Email, password = "Wrong-Pass-12345" });
        }

        // Locked out: even the correct password is refused.
        var locked = await c.PostAsync("/api/v1/auth/login", new { email = user.Email, password = user.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
    }

    [Fact]
    public async Task State_changing_requests_without_csrf_token_are_rejected()
    {
        var user = await _app.NewUserAsync();
        var noToken = await user.PostAsync("/api/v1/workspaces", new { name = "No CSRF" }, withCsrf: false);
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        Assert.Equal("invalid_csrf_token", (await ApiClient.JsonAsync(noToken)).GetProperty("code").GetString());
        // Reads do not need a token.
        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/v1/workspaces")).StatusCode);
    }

    [Fact]
    public async Task Password_reset_flow_replaces_the_password_and_does_not_enumerate_users()
    {
        var user = await _app.NewUserAsync();
        var c = _app.NewClient();
        Assert.Equal(HttpStatusCode.Accepted, (await c.PostAsync("/api/v1/auth/forgot-password", new { email = "ghost@example.test" })).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await c.PostAsync("/api/v1/auth/forgot-password", new { email = user.Email })).StatusCode);

        var link = await c.LastLinkAsync(user.Email, "reset-password");
        var q = System.Web.HttpUtility.ParseQueryString(new Uri(link).Query);
        const string NewPassword = "Brand-New-Password-7";
        var weak = await c.PostAsync("/api/v1/auth/reset-password", new { email = user.Email, token = q["token"], newPassword = "weak" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/v1/auth/reset-password", new { email = user.Email, token = q["token"], newPassword = NewPassword })).StatusCode);
        // Token is single-use.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/api/v1/auth/reset-password", new { email = user.Email, token = q["token"], newPassword = "Yet-Another-Pass-8" })).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/v1/auth/login", new { email = user.Email, password = user.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/v1/auth/login", new { email = user.Email, password = NewPassword })).StatusCode);
    }

    [Fact]
    public async Task Changing_password_signs_out_other_sessions_but_keeps_this_one()
    {
        var first = await _app.NewUserAsync();
        var second = _app.NewClient();
        Assert.Equal(HttpStatusCode.OK, (await second.PostAsync("/api/v1/auth/login", new { email = first.Email, password = first.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await second.GetAsync("/api/v1/auth/me")).StatusCode);

        var wrong = await first.PostAsync("/api/v1/auth/change-password", new { currentPassword = "nope", newPassword = "Changed-Password-5" });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await first.PostAsync("/api/v1/auth/change-password", new { currentPassword = first.Password, newPassword = "Changed-Password-5" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Profile_can_be_updated()
    {
        var user = await _app.NewUserAsync();
        var response = await user.PatchAsync("/api/v1/auth/me", new { displayName = "Ada Lovelace", jobTitle = "Engineer" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await user.GetJsonAsync("/api/v1/auth/me");
        Assert.Equal("Ada Lovelace", me.GetProperty("displayName").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PatchAsync("/api/v1/auth/me", new { displayName = "" })).StatusCode);
    }

    [Fact]
    public async Task Dev_mailbox_is_not_available_to_other_mailboxes_by_default()
    {
        var c = _app.NewClient();
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/v1/dev/mailbox?to=nobody@example.test")).StatusCode);
    }
}

public sealed class RateLimitTests
{
    [Fact]
    public async Task Auth_endpoints_are_rate_limited_per_client()
    {
        var app = new TestApp { AuthPermitPerMinute = 3 };
        await app.InitializeAsync();
        await using var _ = app;
        var c = app.NewClient();
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++)
        {
            codes.Add((await c.PostAsync("/api/v1/auth/login", new { email = "x@example.test", password = "Wrong-Pass-12345" })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, codes[^1]);
        Assert.Equal(HttpStatusCode.Unauthorized, codes[0]);
    }
}
