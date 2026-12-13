using WorkNest.Api;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using WorkNest.Api.Endpoints;
using WorkNest.Api.Http;
using WorkNest.Application;
using WorkNest.Application.Abstractions;
using WorkNest.Infrastructure;
using WorkNest.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    k.Limits.MaxRequestBodySize = SecurityHeadersMiddleware.MaxBodyBytes;
    k.Limits.MaxRequestHeadersTotalSize = 32 * 1024;
});

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplication();
builder.Services.Configure<AppOptions>(builder.Configuration.GetSection(AppOptions.Section));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<SessionTracker>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<EmailThrottle>();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();

builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = "X-XSRF-TOKEN";
    o.Cookie.Name = "wn_csrf";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});

// Cookie session authentication (ADR 0003). Redirects are replaced by plain status codes for an API.
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies(o =>
{
    o.ApplicationCookie?.Configure(c =>
    {
        c.Cookie.Name = "wn_session";
        c.Cookie.HttpOnly = true;
        c.Cookie.SameSite = SameSiteMode.Lax;
        c.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        c.ExpireTimeSpan = TimeSpan.FromHours(8);
        c.SlidingExpiration = true;
        c.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
        c.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
    });
});
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero);
// A cookie is honoured only while its session id is on the server-side allow-list (logout and sign-out-everywhere revoke it).
builder.Services.PostConfigure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme, o =>
{
    var identityValidation = o.Events.OnValidatePrincipal;
    o.Events.OnValidatePrincipal = async ctx =>
    {
        // The security-stamp check may rebuild the principal (and the cookie) from the user store, which drops the session id.
        var sid = ctx.Principal is null ? null : SessionTracker.SidOf(ctx.Principal);
        await identityValidation(ctx);
        if (ctx.Principal is null)
        {
            return;
        }

        if (sid is not null && SessionTracker.SidOf(ctx.Principal) is null && ctx.Principal.Identity is ClaimsIdentity identity)
        {
            identity.AddClaim(new Claim(SessionTracker.ClaimType, sid));
        }

        var userId = ctx.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var tracker = ctx.HttpContext.RequestServices.GetRequiredService<SessionTracker>();
        if (sid is null || !Guid.TryParse(userId, out var id) || !await tracker.IsActiveAsync(id, sid, ctx.HttpContext.RequestAborted))
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }
    };
});
builder.Services.AddAuthorization();

// Brute-force protection for unauthenticated auth endpoints. The limit is read per request so it can be tuned by config.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // General ceiling per signed-in user (or per client address when anonymous). Read per request so it can be tuned by config.
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
    {
        var limit = http.RequestServices.GetRequiredService<IConfiguration>().GetValue("RateLimiting:ApiPermitPerMinute", 600);
        var user = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var key = user is not null ? $"user:{user}" : $"ip:{http.Connection.RemoteIpAddress}";
        return RateLimitPartition.GetFixedWindowLimiter(key,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
    });
    o.AddPolicy("auth", http =>
    {
        var limit = http.RequestServices.GetRequiredService<IConfiguration>().GetValue("RateLimiting:AuthPermitPerMinute", 30);
        return RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
    });
});

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

if (builder.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    builder.Services.AddHostedService<MigrateOnStartup>();
    if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Seed:Demo"))
    {
        builder.Services.AddHostedService<DemoSeeder>(); // runs after migrations (registration order)
    }
}

var app = builder.Build();

app.UseExceptionHandler();

// Behind the bundled nginx proxy the client address arrives in X-Forwarded-For. Honoured only when explicitly enabled,
// because a directly reachable API must not let callers choose their own address (rate limits would be bypassable).
if (app.Configuration.GetValue<bool>("Proxy:TrustForwardedHeaders"))
{
    var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto, ForwardLimit = 1 };
    forwarded.KnownIPNetworks.Clear();
    forwarded.KnownProxies.Clear();
    app.UseForwardedHeaders(forwarded);
}

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<SecurityAuditMiddleware>();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.UseMiddleware<AntiforgeryMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Liveness: process is up. Readiness: dependencies (database) are reachable.
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") });

var api = app.MapGroup("/api/v1");
api.MapAuthEndpoints();
api.MapWorkspaceEndpoints();
api.MapWorkEndpoints();
api.MapInvitationEndpoints();
api.MapBillingEndpoints(simulator: app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Billing:EnableSimulator"));
if (app.Environment.IsDevelopment())
{
    api.MapDevEndpoints();
}

app.Run();

// Exposed for integration tests.
public partial class Program;

internal sealed class MigrateOnStartup(IServiceProvider services) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
