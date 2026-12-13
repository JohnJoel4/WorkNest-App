using System.Net;
using System.Text.Json;

namespace WorkNest.IntegrationTests;

public sealed class TenancyTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;

    public TenancyTests(TestApp app) => _app = app;

    private static async Task<Guid> CreateWorkspaceAsync(ApiClient owner, string name)
    {
        var ws = await owner.PostJsonAsync("/api/v1/workspaces", new { name });
        return ws.GetProperty("id").GetGuid();
    }

    /// <summary>Invites <paramref name="invitee"/> and has them accept through the emailed link.</summary>
    private static async Task JoinAsync(ApiClient owner, Guid workspaceId, ApiClient invitee, string role)
    {
        await owner.PostJsonAsync($"/api/v1/workspaces/{workspaceId}/invitations", new { email = invitee.Email, role });
        var link = await invitee.LastLinkAsync(invitee.Email, "invitations/accept");
        var token = System.Web.HttpUtility.ParseQueryString(new Uri(link).Query)["token"];
        var accepted = await invitee.PostAsync("/api/v1/invitations/accept", new { token });
        Assert.True(accepted.IsSuccessStatusCode, await accepted.Content.ReadAsStringAsync());
    }

    private static async Task<Guid> UserIdAsync(ApiClient c) => (await c.GetJsonAsync("/api/v1/auth/me")).GetProperty("id").GetGuid();

    [Fact]
    public async Task Anonymous_requests_to_workspace_routes_are_unauthorized()
    {
        var c = _app.NewClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/workspaces")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync($"/api/v1/workspaces/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Creating_a_workspace_makes_the_creator_owner_and_lists_it()
    {
        var u = await _app.NewUserAsync();
        var id = await CreateWorkspaceAsync(u, "Acme Corp");
        var list = await u.GetJsonAsync("/api/v1/workspaces");
        var mine = list.EnumerateArray().Single(w => w.GetProperty("id").GetGuid() == id);
        Assert.Equal("Owner", mine.GetProperty("role").GetString());
        Assert.Equal("acme-corp", mine.GetProperty("slug").GetString().AsSpan()[..9].ToString());
        Assert.Equal(HttpStatusCode.BadRequest, (await u.PostAsync("/api/v1/workspaces", new { name = "x" })).StatusCode);
    }

    [Fact]
    public async Task Non_members_get_404_for_every_workspace_route()
    {
        var owner = await _app.NewUserAsync();
        var outsider = await _app.NewUserAsync();
        var id = await CreateWorkspaceAsync(owner, "Private Co");

        foreach (var path in new[] { "", "/members", "/teams", "/invitations" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/workspaces/{id}{path}")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await outsider.PatchAsync($"/api/v1/workspaces/{id}", new { name = "Hijacked" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.DeleteAsync($"/api/v1/workspaces/{id}")).StatusCode);
        Assert.DoesNotContain((await outsider.GetJsonAsync("/api/v1/workspaces")).EnumerateArray(), w => w.GetProperty("id").GetGuid() == id);
    }

    [Fact]
    public async Task Invitation_flow_adds_member_with_the_invited_role_and_is_single_use()
    {
        var owner = await _app.NewUserAsync();
        var guest = await _app.NewUserAsync();
        var id = await CreateWorkspaceAsync(owner, "Invite Co");
        await owner.PostJsonAsync($"/api/v1/workspaces/{id}/invitations", new { email = guest.Email, role = "Member" });
        var link = await guest.LastLinkAsync(guest.Email, "invitations/accept");
        var token = System.Web.HttpUtility.ParseQueryString(new Uri(link).Query)["token"];

        var preview = await guest.GetJsonAsync($"/api/v1/invitations/preview?token={Uri.EscapeDataString(token!)}");
        Assert.Equal("Invite Co", preview.GetProperty("workspaceName").GetString());

        Assert.Equal(HttpStatusCode.OK, (await guest.PostAsync("/api/v1/invitations/accept", new { token })).StatusCode);
        var members = await guest.GetJsonAsync($"/api/v1/workspaces/{id}/members");
        Assert.Equal(2, members.GetArrayLength());
        Assert.Contains(members.EnumerateArray(), m => m.GetProperty("role").GetString() == "Member");

        // Token cannot be reused, even by the same person.
        var again = await guest.PostAsync("/api/v1/invitations/accept", new { token });
        Assert.True(again.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict or HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Invitation_cannot_be_accepted_by_a_different_account()
    {
        var owner = await _app.NewUserAsync();
        var invited = await _app.NewUserAsync();
        var thief = await _app.NewUserAsync();
        var id = await CreateWorkspaceAsync(owner, "Guarded Co");
        await owner.PostJsonAsync($"/api/v1/workspaces/{id}/invitations", new { email = invited.Email, role = "Admin" });
        var link = await invited.LastLinkAsync(invited.Email, "invitations/accept");
        var token = System.Web.HttpUtility.ParseQueryString(new Uri(link).Query)["token"];

        var response = await thief.PostAsync("/api/v1/invitations/accept", new { token });
        Assert.False(response.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await thief.GetAsync($"/api/v1/workspaces/{id}")).StatusCode);
    }

    [Fact]
    public async Task Revoked_invitation_cannot_be_used()
    {
        var owner = await _app.NewUserAsync();
        var invited = await _app.NewUserAsync();
        var id = await CreateWorkspaceAsync(owner, "Revoke Co");
        var inv = await owner.PostJsonAsync($"/api/v1/workspaces/{id}/invitations", new { email = invited.Email, role = "Member" });
        var link = await invited.LastLinkAsync(invited.Email, "invitations/accept");
        var token = System.Web.HttpUtility.ParseQueryString(new Uri(link).Query)["token"];
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/v1/workspaces/{id}/invitations/{inv.GetProperty("id").GetGuid()}")).StatusCode);
        Assert.False((await invited.PostAsync("/api/v1/invitations/accept", new { token })).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Role_rules_are_enforced_on_the_server()
    {
        var owner = await _app.NewUserAsync();
        var admin = await _app.NewUserAsync();
        var member = await _app.NewUserAsync();
        var id = await CreateWorkspaceAsync(owner, "Roles Co");
        await JoinAsync(owner, id, admin, "Admin");
        await JoinAsync(owner, id, member, "Member");
        var ownerId = await UserIdAsync(owner);
        var memberId = await UserIdAsync(member);
        var adminId = await UserIdAsync(admin);
        var ws = $"/api/v1/workspaces/{id}";

        // Members cannot manage anything.
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PatchAsync(ws, new { name = "Nope" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsync($"{ws}/invitations", new { email = "x@example.test", role = "Member" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PatchAsync($"{ws}/members/{adminId}", new { role = "Member" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync($"{ws}/members")).StatusCode);

        // Admins manage members below Admin but cannot touch Owners or promote to Owner.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PatchAsync($"{ws}/members/{memberId}", new { role = "Guest" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PatchAsync($"{ws}/members/{ownerId}", new { role = "Member" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PatchAsync($"{ws}/members/{memberId}", new { role = "Owner" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.DeleteAsync($"{ws}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.DeleteAsync($"{ws}/members/{ownerId}")).StatusCode);

        // Owners can rename and promote.
        Assert.Equal(HttpStatusCode.OK, (await owner.PatchAsync(ws, new { name = "Roles Co Renamed" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PatchAsync($"{ws}/members/{memberId}", new { role = "Admin" })).StatusCode);
    }

    [Fact]
    public async Task The_last_owner_cannot_leave_be_demoted_or_removed()
    {
        var owner = await _app.NewUserAsync();
        var id = await CreateWorkspaceAsync(owner, "Solo Co");
        var ownerId = await UserIdAsync(owner);
        var ws = $"/api/v1/workspaces/{id}";

        var leave = await owner.PostAsync($"{ws}/leave");
        Assert.Equal(HttpStatusCode.Conflict, leave.StatusCode);
        Assert.Equal("last_owner", (await ApiClient.JsonAsync(leave)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PatchAsync($"{ws}/members/{ownerId}", new { role = "Admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.DeleteAsync($"{ws}/members/{ownerId}")).StatusCode);

        // With a second owner the first may leave.
        var second = await _app.NewUserAsync();
        await JoinAsync(owner, id, second, "Owner");
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"{ws}/leave")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(ws)).StatusCode);
    }

    [Fact]
    public async Task Teams_are_scoped_to_their_workspace()
    {
        var a = await _app.NewUserAsync();
        var b = await _app.NewUserAsync();
        var wsA = await CreateWorkspaceAsync(a, "Team Co A");
        var wsB = await CreateWorkspaceAsync(b, "Team Co B");
        var team = await a.PostJsonAsync($"/api/v1/workspaces/{wsA}/teams", new { name = "Platform", description = "Core" });
        var teamId = team.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsync($"/api/v1/workspaces/{wsA}/teams", new { name = "Platform" })).StatusCode);
        // The same name is fine in another workspace.
        Assert.Equal(HttpStatusCode.Created, (await b.PostAsync($"/api/v1/workspaces/{wsB}/teams", new { name = "Platform" })).StatusCode);

        // Team id from A is invisible through B's route and cannot be mutated there.
        Assert.Equal(HttpStatusCode.NotFound, (await b.PutAsync($"/api/v1/workspaces/{wsB}/teams/{teamId}", new { name = "Stolen" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.DeleteAsync($"/api/v1/workspaces/{wsB}/teams/{teamId}")).StatusCode);

        // Adding a user who is not a member of the workspace fails.
        var bId = await UserIdAsync(b);
        var add = await a.PutAsync($"/api/v1/workspaces/{wsA}/teams/{teamId}/members/{bId}");
        Assert.True(add.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest or HttpStatusCode.Conflict);

        var aId = await UserIdAsync(a);
        Assert.Equal(HttpStatusCode.NoContent, (await a.PutAsync($"/api/v1/workspaces/{wsA}/teams/{teamId}/members/{aId}")).StatusCode);
        var teams = await a.GetJsonAsync($"/api/v1/workspaces/{wsA}/teams");
        Assert.Equal(1, teams[0].GetProperty("memberIds").GetArrayLength());
        Assert.Equal(HttpStatusCode.NoContent, (await a.DeleteAsync($"/api/v1/workspaces/{wsA}/teams/{teamId}")).StatusCode);
    }

    [Fact]
    public async Task Removing_a_member_also_removes_them_from_teams()
    {
        var owner = await _app.NewUserAsync();
        var member = await _app.NewUserAsync();
        var id = await CreateWorkspaceAsync(owner, "Cleanup Co");
        await JoinAsync(owner, id, member, "Member");
        var memberId = await UserIdAsync(member);
        var team = await owner.PostJsonAsync($"/api/v1/workspaces/{id}/teams", new { name = "Ops" });
        var teamId = team.GetProperty("id").GetGuid();
        await owner.PutAsync($"/api/v1/workspaces/{id}/teams/{teamId}/members/{memberId}");

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/v1/workspaces/{id}/members/{memberId}")).StatusCode);
        var teams = await owner.GetJsonAsync($"/api/v1/workspaces/{id}/teams");
        Assert.Equal(0, teams[0].GetProperty("memberIds").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync($"/api/v1/workspaces/{id}")).StatusCode);
    }

    [Fact]
    public async Task Deleting_a_workspace_removes_its_data()
    {
        var owner = await _app.NewUserAsync();
        var id = await CreateWorkspaceAsync(owner, "Doomed Co");
        await owner.PostJsonAsync($"/api/v1/workspaces/{id}/teams", new { name = "Gone" });
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/v1/workspaces/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/v1/workspaces/{id}")).StatusCode);
        Assert.DoesNotContain((await owner.GetJsonAsync("/api/v1/workspaces")).EnumerateArray(), w => w.GetProperty("id").GetGuid() == id);
    }
}
