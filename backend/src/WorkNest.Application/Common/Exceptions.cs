namespace WorkNest.Application.Common;

/// <summary>Base class for expected, user-facing failures. Mapped to RFC 9457 problem details by the API.</summary>
public class AppException(string code, string message, int statusCode) : Exception(message)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }
}

public sealed class NotFoundException(string message = "Resource not found.")
    : AppException("not_found", message, 404);

public sealed class ForbiddenException(string message = "You do not have permission to do that.", string code = "forbidden")
    : AppException(code, message, 403);

public sealed class ConflictException(string code, string message)
    : AppException(code, message, 409);

public sealed class ValidationException : AppException
{
    public ValidationException(IReadOnlyDictionary<string, string[]> errors, string message = "One or more validation errors occurred.")
        : base("validation_failed", message, 400)
    {
        Errors = errors;
    }

    public static ValidationException For(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = [message] });
}
