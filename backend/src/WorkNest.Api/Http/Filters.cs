using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using WorkNest.Application.Abstractions;

namespace WorkNest.Api.Http;

/// <summary>
/// Resolves the workspace from the route and verifies the caller is a member. Non-members get 404 so that
/// the existence of other tenants is never revealed. Sets the tenant context used by query filters.
/// </summary>
public sealed class WorkspaceScopeFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!Guid.TryParse(http.GetRouteValue("workspaceId")?.ToString(), out var workspaceId))
        {
            return Results.NotFound();
        }

        var user = http.RequestServices.GetRequiredService<ICurrentUser>();
        var db = http.RequestServices.GetRequiredService<IAppDbContext>();
        var userId = user.UserId;
        var membership = await db.Memberships.AsNoTracking()
            .FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == userId, http.RequestAborted);
        if (membership is null)
        {
            return Results.NotFound();
        }

        http.RequestServices.GetRequiredService<ITenantContext>().Set(workspaceId, membership.Role);
        return await next(context);
    }
}

/// <summary>Rejects state-changing API requests that lack a valid antiforgery token (CSRF defense, ADR 0003).</summary>
public sealed class AntiforgeryMiddleware(RequestDelegate next, ILogger<AntiforgeryMiddleware> logger)
{
    private static readonly string[] SafeMethods = ["GET", "HEAD", "OPTIONS", "TRACE"];

    public async Task InvokeAsync(HttpContext context, IAntiforgery antiforgery)
    {
        var path = context.Request.Path;
        var needsCheck = path.StartsWithSegments("/api")
            && !SafeMethods.Contains(context.Request.Method, StringComparer.OrdinalIgnoreCase)
            && !path.StartsWithSegments("/api/v1/webhooks"); // webhooks authenticate by signature instead
        if (needsCheck)
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                logger.LogWarning("Security event: rejected CSRF token {Method} {Path} ip={Ip}", context.Request.Method, path.Value, context.Connection.RemoteIpAddress);
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsJsonAsync(new
                {
                    status = 400,
                    title = "Missing or invalid CSRF token.",
                    code = "invalid_csrf_token",
                });
                return;
            }
        }

        await next(context);
    }
}
