using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using WorkNest.Application.Common;

namespace WorkNest.Api.Http;

/// <summary>Maps expected application failures to RFC 9457 problem details; hides everything else behind a generic 500.</summary>
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails problem;
        if (exception is AppException app)
        {
            problem = new ProblemDetails { Status = app.StatusCode, Title = app.Message, Type = $"https://worknest.dev/problems/{app.Code}" };
            problem.Extensions["code"] = app.Code;
            if (app.Errors is not null)
            {
                problem.Extensions["errors"] = app.Errors;
            }
        }
        else if (exception is BadHttpRequestException bad)
        {
            // Malformed or oversized request: unknown enum value, invalid JSON, body over the size limit.
            problem = new ProblemDetails { Status = bad.StatusCode, Title = bad.StatusCode == 413 ? "The request body is too large." : "The request could not be read. Check the JSON and the values sent.", Type = "https://worknest.dev/problems/bad_request" };
            problem.Extensions["code"] = bad.StatusCode == 413 ? "payload_too_large" : "bad_request";
        }
        else if (exception is DbUpdateException { InnerException: PostgresException { SqlState: "22021" or "22P05" } })
        {
            problem = new ProblemDetails { Status = 400, Title = "Text contains characters that are not allowed.", Type = "https://worknest.dev/problems/invalid_text" };
            problem.Extensions["code"] = "invalid_text";
        }
        else
        {
            logger.LogError(exception, "Unhandled exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
            problem = new ProblemDetails { Status = 500, Title = "An unexpected error occurred.", Type = "https://worknest.dev/problems/internal_error" };
            problem.Extensions["code"] = "internal_error";
        }

        httpContext.Response.StatusCode = problem.Status!.Value;
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }
}
