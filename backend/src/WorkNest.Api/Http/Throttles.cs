using Microsoft.Extensions.Caching.Memory;

namespace WorkNest.Api.Http;

/// <summary>
/// Limits how many emails one address can be sent per action, so the registration, confirmation and reset endpoints
/// cannot be used to flood someone's inbox from many IPs. Callers still answer 202 either way (no enumeration).
/// In-memory: per instance and reset on restart; move to a shared store if the API is ever scaled out.
/// </summary>
public sealed class EmailThrottle(IMemoryCache cache, TimeProvider clock)
{
    private const int MaxPerWindow = 3;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    private sealed class Counter { public int Count; public DateTimeOffset Start; }

    public bool TryAcquire(string action, string email)
    {
        var now = clock.GetUtcNow();
        var key = $"email-throttle:{action}:{email.ToLowerInvariant()}";
        var counter = cache.GetOrCreate(key, e => { e.AbsoluteExpirationRelativeToNow = Window; return new Counter { Start = now }; })!;
        lock (counter)
        {
            return ++counter.Count <= MaxPerWindow;
        }
    }
}
