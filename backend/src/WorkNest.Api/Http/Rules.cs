using System.Net.Mail;
using WorkNest.Application.Common;

namespace WorkNest.Api.Http;

/// <summary>Small input validation helpers; all failures surface as 400 problem details.</summary>
public static class Rules
{
    public static string Text(string? value, string field, int min, int max)
    {
        value = value?.Trim() ?? string.Empty;
        if (value.Length < min || value.Length > max)
        {
            throw ValidationException.For(field, $"Must be between {min} and {max} characters.");
        }

        return value;
    }

    public static string Email(string? value, string field = "email")
    {
        value = value?.Trim().ToLowerInvariant() ?? string.Empty;
        if (value.Length > 254 || !MailAddress.TryCreate(value, out var parsed) || parsed.Address != value)
        {
            throw ValidationException.For(field, "Enter a valid email address.");
        }

        return value;
    }

    public static string Required(string? value, string field, int max = 4096)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > max)
        {
            throw ValidationException.For(field, "A value is required.");
        }

        return value;
    }
}
