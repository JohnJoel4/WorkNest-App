using System.Security.Cryptography;
using System.Text;
using WorkNest.Application.Common;

namespace WorkNest.Application.Billing;

/// <summary>Verifies the <c>Stripe-Signature</c> header: HMAC-SHA256 over "timestamp.payload" with a replay window.</summary>
public static class StripeSignature
{
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    public static string Sign(string secret, long timestamp, string payload)
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{payload}"));
        return Convert.ToHexStringLower(hash);
    }

    public static void Verify(string? header, string payload, string? secret, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(secret))
        {
            throw new AppException("billing_not_configured", "Stripe webhooks are not configured.", 503);
        }

        long? timestamp = null;
        var signatures = new List<string>();
        foreach (var part in (header ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2)
            {
                continue;
            }

            if (kv[0] == "t" && long.TryParse(kv[1], out var t)) timestamp = t;
            else if (kv[0] == "v1") signatures.Add(kv[1]);
        }

        if (timestamp is null || signatures.Count == 0)
        {
            throw Invalid();
        }

        var age = now - DateTimeOffset.FromUnixTimeSeconds(timestamp.Value);
        if (age.Duration() > Tolerance)
        {
            throw Invalid();
        }

        var expected = Encoding.ASCII.GetBytes(Sign(secret, timestamp.Value, payload));
        var matches = signatures.Any(s => CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(s)));
        if (!matches)
        {
            throw Invalid();
        }
    }

    private static AppException Invalid() => new("invalid_signature", "Invalid webhook signature.", 400);
}
