using Microsoft.AspNetCore.RateLimiting;
using WorkNest.Api.Contracts;
using WorkNest.Api.Http;
using WorkNest.Application.Tenancy;
using WorkNest.Infrastructure.Email;
using WorkNest.Infrastructure.Persistence;

namespace WorkNest.Api.Endpoints;

public static class InvitationEndpoints
{
    public static void MapInvitationEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/invitations");
        g.MapGet("/preview", (string token, InvitationService s, CancellationToken ct) => s.PreviewAsync(Rules.Required(token, "token"), ct))
            .RequireRateLimiting("auth");
        g.MapPost("/accept", (TokenRequest r, InvitationService s, CancellationToken ct) => s.AcceptAsync(Rules.Required(r.Token, "token"), ct))
            .RequireAuthorization().RequireRateLimiting("auth");
    }

    /// <summary>Development-only: read the emails captured by the local mailbox.</summary>
    public static void MapDevEndpoints(this RouteGroupBuilder api) =>
        api.MapGet("/dev/mailbox", async (string? to, AppDbContext db, CancellationToken ct) =>
            (await db.LatestAsync(to?.Trim().ToLowerInvariant(), 50, ct)).Select(e => new { e.Id, e.To, e.Subject, e.Body, e.CreatedAt }));
}
