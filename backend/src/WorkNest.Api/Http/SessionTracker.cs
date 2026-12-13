using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using WorkNest.Infrastructure.Identity;
using WorkNest.Infrastructure.Persistence;

namespace WorkNest.Api.Http;

/// <summary>
/// Server-side allow-list of active sessions. Each sign-in gets a random session id carried in the cookie; the id is
/// also stored in the Identity user-token table (no schema change). A cookie whose id is not on the list is refused, so
/// logging out really ends that session even if the cookie was copied earlier. Sessions are capped at 30 days.
/// </summary>
public sealed class SessionTracker(AppDbContext db, TimeProvider clock)
{
    public const string ClaimType = "wn_sid";
    private const string Provider = "WorkNest.Session";
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    public async Task<Claim> StartAsync(Guid userId, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var cutoff = now - MaxAge;
        var old = await db.UserTokens.Where(t => t.UserId == userId && t.LoginProvider == Provider).ToListAsync(ct);
        db.UserTokens.RemoveRange(old.Where(t => !DateTimeOffset.TryParse(t.Value, out var created) || created < cutoff));
        var sid = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));
        db.UserTokens.Add(new IdentityUserToken<Guid> { UserId = userId, LoginProvider = Provider, Name = sid, Value = now.ToString("O") });
        await db.SaveChangesAsync(ct);
        return new Claim(ClaimType, sid);
    }

    public async Task<bool> IsActiveAsync(Guid userId, string sid, CancellationToken ct = default)
    {
        var token = await db.UserTokens.AsNoTracking()
            .FirstOrDefaultAsync(t => t.UserId == userId && t.LoginProvider == Provider && t.Name == sid, ct);
        return token is not null && DateTimeOffset.TryParse(token.Value, out var created) && created > clock.GetUtcNow() - MaxAge;
    }

    public Task EndAsync(Guid userId, string? sid, CancellationToken ct = default) =>
        sid is null ? Task.CompletedTask
            : db.UserTokens.Where(t => t.UserId == userId && t.LoginProvider == Provider && t.Name == sid).ExecuteDeleteAsync(ct);

    public Task EndAllAsync(Guid userId, CancellationToken ct = default) =>
        db.UserTokens.Where(t => t.UserId == userId && t.LoginProvider == Provider).ExecuteDeleteAsync(ct);

    public static string? SidOf(ClaimsPrincipal user) => user.FindFirstValue(ClaimType);
}
