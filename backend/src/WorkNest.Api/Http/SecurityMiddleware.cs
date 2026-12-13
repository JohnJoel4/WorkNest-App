using System.Security.Claims;

namespace WorkNest.Api.Http;

/// <summary>Response headers for an API that serves only JSON, plus a request size ceiling.</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next, IHostEnvironment env)
{
    public const long MaxBodyBytes = 1024 * 1024;

    public async Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        context.Response.OnStarting(() =>
        {
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Cache-Control"] = "no-store";
            headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            if (!env.IsDevelopment())
            {
                headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
            }

            return Task.CompletedTask;
        });

        if (context.Request.ContentLength > MaxBodyBytes)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            await context.Response.WriteAsJsonAsync(new { status = 413, title = "The request body is too large.", code = "payload_too_large" });
            return;
        }

        await next(context);
    }
}

/// <summary>
/// Writes a structured warning for responses that signal probing or abuse (401, 403, 429, rejected CSRF).
/// Logs the route path only, never the query string (it can carry tokens), and never request bodies.
/// </summary>
public sealed class SecurityAuditMiddleware(RequestDelegate next, ILogger<SecurityAuditMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        await next(context);
        var status = context.Response.StatusCode;
        if (context.Request.Path.StartsWithSegments("/api") && status is 401 or 403 or 429 or 413)
        {
            logger.LogWarning("Security event: {Status} {Method} {Path} user={UserId} ip={Ip}",
                status, context.Request.Method, context.Request.Path.Value,
                context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous",
                context.Connection.RemoteIpAddress);
        }
    }
}
