using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WorkNest.IntegrationTests;

public class HealthEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client = factory
        .WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Default",
            "Host=localhost;Port=5432;Database=worknest_test;Username=test;Password=test"))
        .CreateClient();

    [Fact]
    public async Task Liveness_returns_ok_without_touching_dependencies()
    {
        var response = await _client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        var response = await _client.GetAsync("/health/live");
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }
}
