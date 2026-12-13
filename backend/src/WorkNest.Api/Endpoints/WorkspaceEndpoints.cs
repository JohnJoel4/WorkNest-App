using WorkNest.Api.Contracts;
using WorkNest.Api.Http;
using WorkNest.Application.Tenancy;

namespace WorkNest.Api.Endpoints;

public static class WorkspaceEndpoints
{
    public static void MapWorkspaceEndpoints(this RouteGroupBuilder api)
    {
        var top = api.MapGroup("/workspaces").RequireAuthorization();
        top.MapGet("", (WorkspaceService s, CancellationToken ct) => s.ListMineAsync(ct));
        top.MapPost("", async (NameRequest r, WorkspaceService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(Rules.Text(r.Name, "name", 2, 80), ct);
            return Results.Created($"/api/v1/workspaces/{created.Id}", created);
        });

        var ws = api.MapGroup("/workspaces/{workspaceId:guid}").RequireAuthorization().AddEndpointFilter<WorkspaceScopeFilter>();
        ws.MapGet("", (WorkspaceService s, CancellationToken ct) => s.GetCurrentAsync(ct));
        ws.MapPatch("", (NameRequest r, WorkspaceService s, CancellationToken ct) => s.RenameAsync(Rules.Text(r.Name, "name", 2, 80), ct));
        ws.MapDelete("", async (WorkspaceService s, CancellationToken ct) => { await s.DeleteAsync(ct); return Results.NoContent(); });

        ws.MapGet("/members", (MemberService s, CancellationToken ct) => s.ListAsync(ct));
        ws.MapPatch("/members/{userId:guid}", async (Guid userId, ChangeRoleRequest r, MemberService s, CancellationToken ct) =>
        {
            await s.ChangeRoleAsync(userId, r.Role, ct);
            return Results.NoContent();
        });
        ws.MapDelete("/members/{userId:guid}", async (Guid userId, MemberService s, CancellationToken ct) =>
        {
            await s.RemoveAsync(userId, ct);
            return Results.NoContent();
        });
        ws.MapPost("/leave", async (MemberService s, CancellationToken ct) => { await s.LeaveAsync(ct); return Results.NoContent(); });

        ws.MapGet("/invitations", (InvitationService s, CancellationToken ct) => s.ListPendingAsync(ct));
        ws.MapPost("/invitations", async (InviteRequest r, InvitationService s, CancellationToken ct) =>
            Results.Created("/api/v1/invitations", await s.CreateAsync(Rules.Email(r.Email), r.Role, ct)));
        ws.MapDelete("/invitations/{id:guid}", async (Guid id, InvitationService s, CancellationToken ct) =>
        {
            await s.RevokeAsync(id, ct);
            return Results.NoContent();
        });

        ws.MapGet("/teams", (TeamService s, CancellationToken ct) => s.ListAsync(ct));
        ws.MapPost("/teams", async (TeamRequest r, TeamService s, CancellationToken ct) =>
            Results.Created("", await s.CreateAsync(Rules.Text(r.Name, "name", 2, 80), Description(r), ct)));
        ws.MapPut("/teams/{teamId:guid}", (Guid teamId, TeamRequest r, TeamService s, CancellationToken ct) =>
            s.UpdateAsync(teamId, Rules.Text(r.Name, "name", 2, 80), Description(r), ct));
        ws.MapDelete("/teams/{teamId:guid}", async (Guid teamId, TeamService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(teamId, ct);
            return Results.NoContent();
        });
        ws.MapPut("/teams/{teamId:guid}/members/{userId:guid}", async (Guid teamId, Guid userId, TeamService s, CancellationToken ct) =>
        {
            await s.AddMemberAsync(teamId, userId, ct);
            return Results.NoContent();
        });
        ws.MapDelete("/teams/{teamId:guid}/members/{userId:guid}", async (Guid teamId, Guid userId, TeamService s, CancellationToken ct) =>
        {
            await s.RemoveMemberAsync(teamId, userId, ct);
            return Results.NoContent();
        });
    }

    private static string? Description(TeamRequest r) =>
        string.IsNullOrWhiteSpace(r.Description) ? null : Rules.Text(r.Description, "description", 1, 500);
}
