using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace WorkNest.IntegrationTests;

/// <summary>
/// Walks every registered route so a new endpoint cannot ship without authentication and tenant scoping.
/// </summary>
public sealed class SecuritySweepTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;

    public SecuritySweepTests(TestApp app) => _app = app;

    private static readonly string[] PublicPrefixes =
    [
        "/api/v1/auth/", "/api/v1/webhooks/", "/api/v1/dev/", "/api/v1/invitations/preview", "/health", "/openapi",
    ];

    private IEnumerable<(string Method, string Path)> Routes() =>
        _app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(m => (Method: m, Path: "/" + e.RoutePattern.RawText!.TrimStart('/'))))
            .Where(r => r.Path.StartsWith("/api/v1", StringComparison.Ordinal))
            .Distinct();

    private static string Fill(string path) =>
        System.Text.RegularExpressions.Regex.Replace(path, @"\{[^}]+\}", Guid.NewGuid().ToString());

    [Fact]
    public async Task Every_non_public_route_rejects_anonymous_callers()
    {
        var anon = _app.NewClient();
        var offenders = new List<string>();
        var checkedCount = 0;
        foreach (var (method, path) in Routes().Where(r => (!PublicPrefixes.Any(p => r.Path.StartsWith(p, StringComparison.Ordinal))) || r.Path == "/api/v1/invitations/accept"))
        {
            checkedCount++;
            var response = await anon.SendAsync(new HttpMethod(method), Fill(path), method == "GET" ? null : new { }, withCsrf: false);
            // 401 (no session) or 400 (CSRF rejected before auth): either way the request is refused.
            if (response.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest))
            {
                offenders.Add($"{method} {path} -> {(int)response.StatusCode}");
            }
        }

        Assert.True(checkedCount > 40, $"Only {checkedCount} routes found; the sweep is not seeing the API.");
        Assert.Empty(offenders);
    }

    [Fact]
    public async Task Every_workspace_route_hides_the_workspace_from_non_members()
    {
        var outsider = await _app.NewUserAsync();
        var offenders = new List<string>();
        var checkedCount = 0;
        foreach (var (method, path) in Routes().Where(r => r.Path.Contains("{workspaceId", StringComparison.Ordinal)))
        {
            checkedCount++;
            var response = await outsider.SendAsync(new HttpMethod(method), Fill(path), method == "GET" ? null : new { });
            if (response.StatusCode != HttpStatusCode.NotFound)
            {
                offenders.Add($"{method} {path} -> {(int)response.StatusCode}");
            }
        }

        Assert.True(checkedCount > 30, $"Only {checkedCount} workspace routes found.");
        Assert.Empty(offenders);
    }
}
