using System.Net;
using System.Text.Json;

namespace WorkNest.IntegrationTests;

public sealed class InsightsTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;

    public InsightsTests(TestApp app) => _app = app;

    private sealed record Ctx(ApiClient Owner, string Base, Guid Project)
    {
        public string Items => $"{Base}/projects/{Project}/items";
    }

    private async Task<Ctx> NewWorkspaceAsync(string key = "NT")
    {
        var owner = await _app.NewUserAsync();
        var ws = (await owner.PostJsonAsync("/api/v1/workspaces", new { name = "Insight Co" })).GetProperty("id").GetGuid();
        var b = $"/api/v1/workspaces/{ws}";
        var project = (await owner.PostJsonAsync($"{b}/projects", new { key, name = "Main" })).GetProperty("id").GetGuid();
        return new Ctx(owner, b, project);
    }

    private static async Task JoinAsync(Ctx c, ApiClient user, string role)
    {
        await c.Owner.PostJsonAsync($"{c.Base}/invitations", new { email = user.Email, role });
        var link = await user.LastLinkAsync(user.Email, "invitations/accept");
        var token = System.Web.HttpUtility.ParseQueryString(new Uri(link).Query)["token"];
        (await user.PostAsync("/api/v1/invitations/accept", new { token })).EnsureSuccessStatusCode();
    }

    private static async Task<Guid> UserIdAsync(ApiClient c) => (await c.GetJsonAsync("/api/v1/auth/me")).GetProperty("id").GetGuid();

    private static async Task<Guid> NewItemAsync(ApiClient who, Ctx c, string title, object? extra = null)
    {
        var body = new Dictionary<string, object?> { ["type"] = "Task", ["title"] = title, ["priority"] = "Medium" };
        if (extra is not null)
        {
            foreach (var p in extra.GetType().GetProperties()) body[p.Name] = p.GetValue(extra);
        }

        return (await who.PostJsonAsync(c.Items, body)).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> InboxAsync(ApiClient who, Ctx c, bool unread = false) =>
        await who.GetJsonAsync($"{c.Base}/notifications{(unread ? "?unread=true" : "")}");

    [Fact]
    public async Task Assigning_commenting_and_status_changes_notify_the_right_people()
    {
        var c = await NewWorkspaceAsync();
        var bob = await _app.NewUserAsync("Bob");
        var cy = await _app.NewUserAsync("Cy");
        await JoinAsync(c, bob, "Member");
        await JoinAsync(c, cy, "Member");
        var bobId = await UserIdAsync(bob);

        // Owner reports an item assigned to Bob: Bob is told, the owner (the actor) is not.
        var item = await NewItemAsync(c.Owner, c, "Fix checkout", new { assigneeId = bobId });
        var bobInbox = await InboxAsync(bob, c);
        Assert.Equal(1, bobInbox.GetProperty("unread").GetInt32());
        Assert.Equal("assigned", bobInbox.GetProperty("items")[0].GetProperty("kind").GetString());
        Assert.Equal("NT-1", bobInbox.GetProperty("items")[0].GetProperty("itemKey").GetString());
        Assert.Equal(0, (await InboxAsync(c.Owner, c)).GetProperty("unread").GetInt32());

        // Bob comments: the reporter (owner) hears about it, Bob (author) and uninvolved Cy do not.
        await bob.PostJsonAsync($"{c.Base}/items/{item}/comments", new { body = "On it" });
        Assert.Equal("commented", (await InboxAsync(c.Owner, c)).GetProperty("items")[0].GetProperty("kind").GetString());
        Assert.Equal(1, (await InboxAsync(bob, c)).GetProperty("unread").GetInt32());
        Assert.Equal(0, (await InboxAsync(cy, c)).GetProperty("unread").GetInt32());

        // The owner moves it to Done: Bob (assignee) is notified, the owner is not.
        await c.Owner.PatchAsync($"{c.Base}/items/{item}", new { status = "Done" });
        var kinds = (await InboxAsync(bob, c)).GetProperty("items").EnumerateArray().Select(n => n.GetProperty("kind").GetString()).ToList();
        Assert.Contains("status_changed", kinds);

        // Reassigning to Cy notifies Cy only.
        await c.Owner.PatchAsync($"{c.Base}/items/{item}", new { assigneeId = await UserIdAsync(cy) });
        Assert.Equal(1, (await InboxAsync(cy, c)).GetProperty("unread").GetInt32());

        // Assigning yourself is silent.
        await NewItemAsync(c.Owner, c, "Self assigned", new { assigneeId = await UserIdAsync(c.Owner) });
        Assert.Equal(1, (await InboxAsync(c.Owner, c)).GetProperty("unread").GetInt32());
    }

    [Fact]
    public async Task Notifications_can_be_marked_read_and_belong_to_their_recipient()
    {
        var c = await NewWorkspaceAsync();
        var bob = await _app.NewUserAsync("Bob");
        await JoinAsync(c, bob, "Member");
        var bobId = await UserIdAsync(bob);
        await NewItemAsync(c.Owner, c, "One", new { assigneeId = bobId });
        await NewItemAsync(c.Owner, c, "Two", new { assigneeId = bobId });

        var inbox = await InboxAsync(bob, c, unread: true);
        Assert.Equal(2, inbox.GetProperty("items").GetArrayLength());
        var first = inbox.GetProperty("items")[0].GetProperty("id").GetGuid();

        // The owner cannot touch Bob's notification.
        Assert.Equal(HttpStatusCode.NotFound, (await c.Owner.PostAsync($"{c.Base}/notifications/{first}/read")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await bob.PostAsync($"{c.Base}/notifications/{first}/read")).StatusCode);
        var after = await InboxAsync(bob, c);
        Assert.Equal(1, after.GetProperty("unread").GetInt32());
        Assert.Equal(2, after.GetProperty("items").GetArrayLength());
        Assert.Equal(1, (await InboxAsync(bob, c, unread: true)).GetProperty("items").GetArrayLength());

        Assert.Equal(HttpStatusCode.NoContent, (await bob.PostAsync($"{c.Base}/notifications/read-all")).StatusCode);
        Assert.Equal(0, (await InboxAsync(bob, c)).GetProperty("unread").GetInt32());
    }

    [Fact]
    public async Task Notifications_are_scoped_to_one_workspace_and_removed_with_the_membership()
    {
        var a = await NewWorkspaceAsync();
        var b = await NewWorkspaceAsync();
        var bob = await _app.NewUserAsync("Bob");
        await JoinAsync(a, bob, "Member");
        await JoinAsync(b, bob, "Member");
        var bobId = await UserIdAsync(bob);
        await NewItemAsync(a.Owner, a, "In A", new { assigneeId = bobId });

        Assert.Equal(1, (await InboxAsync(bob, a)).GetProperty("unread").GetInt32());
        Assert.Equal(0, (await InboxAsync(bob, b)).GetProperty("unread").GetInt32());

        Assert.Equal(HttpStatusCode.NoContent, (await a.Owner.DeleteAsync($"{a.Base}/members/{bobId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"{a.Base}/notifications")).StatusCode);
        // Re-joining later does not resurrect old notifications.
        await JoinAsync(a, bob, "Member");
        Assert.Equal(0, (await InboxAsync(bob, a)).GetProperty("unread").GetInt32());
    }

    [Fact]
    public async Task Dashboard_reports_accurate_counts()
    {
        var c = await NewWorkspaceAsync();
        var me = await UserIdAsync(c.Owner);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await NewItemAsync(c.Owner, c, "Overdue urgent", new { priority = "Urgent", dueDate = today.AddDays(-3).ToString("yyyy-MM-dd"), assigneeId = me });
        await NewItemAsync(c.Owner, c, "Due soon", new { type = "Bug", dueDate = today.AddDays(2).ToString("yyyy-MM-dd") });
        await NewItemAsync(c.Owner, c, "Far away", new { dueDate = today.AddDays(30).ToString("yyyy-MM-dd") });
        var finished = await NewItemAsync(c.Owner, c, "Finished", new { priority = "Low", dueDate = today.AddDays(-9).ToString("yyyy-MM-dd") });
        await c.Owner.PatchAsync($"{c.Base}/items/{finished}", new { status = "Done" });
        var wip = await NewItemAsync(c.Owner, c, "In flight", new { assigneeId = me });
        await c.Owner.PatchAsync($"{c.Base}/items/{wip}", new { status = "InProgress" });

        var d = await c.Owner.GetJsonAsync($"{c.Base}/dashboard");
        Assert.Equal(4, d.GetProperty("open").GetInt32());
        Assert.Equal(1, d.GetProperty("done").GetInt32());
        Assert.Equal(1, d.GetProperty("overdue").GetInt32()); // finished items are never overdue
        Assert.Equal(1, d.GetProperty("dueSoon").GetInt32());
        Assert.Equal(2, d.GetProperty("unassigned").GetInt32());
        Assert.Equal(1, d.GetProperty("completedLast7Days").GetInt32());

        int Count(string list, string name) => d.GetProperty(list).EnumerateArray().Single(x => x.GetProperty("name").GetString() == name).GetProperty("count").GetInt32();
        Assert.Equal(3, Count("byStatus", "Todo"));
        Assert.Equal(1, Count("byStatus", "InProgress"));
        Assert.Equal(1, Count("byStatus", "Done"));
        Assert.Equal(1, Count("openByPriority", "Urgent"));
        Assert.Equal(0, Count("openByPriority", "Low"));
        Assert.Equal(1, Count("openByType", "Bug"));

        var workload = d.GetProperty("workload").EnumerateArray().ToList();
        Assert.Equal(2, workload.Single(w => w.GetProperty("userId").ValueKind != JsonValueKind.Null).GetProperty("open").GetInt32());
        Assert.Equal("Overdue urgent", d.GetProperty("overdueItems")[0].GetProperty("title").GetString());

        var trend = d.GetProperty("trend").EnumerateArray().ToList();
        Assert.Equal(14, trend.Count);
        Assert.Equal(5, trend[^1].GetProperty("created").GetInt32());
        Assert.Equal(1, trend[^1].GetProperty("completed").GetInt32());
    }

    [Fact]
    public async Task Dashboard_can_be_scoped_to_a_project_and_never_crosses_workspaces()
    {
        var c = await NewWorkspaceAsync("AAA");
        var other = (await c.Owner.PostJsonAsync($"{c.Base}/projects", new { key = "BBB", name = "Second" })).GetProperty("id").GetGuid();
        await NewItemAsync(c.Owner, c, "In A");
        await c.Owner.PostJsonAsync($"{c.Base}/projects/{other}/items", new { type = "Task", title = "In B 1", priority = "Low" });
        await c.Owner.PostJsonAsync($"{c.Base}/projects/{other}/items", new { type = "Task", title = "In B 2", priority = "Low" });

        Assert.Equal(3, (await c.Owner.GetJsonAsync($"{c.Base}/dashboard")).GetProperty("open").GetInt32());
        Assert.Equal(2, (await c.Owner.GetJsonAsync($"{c.Base}/dashboard?projectId={other}")).GetProperty("open").GetInt32());

        var stranger = await NewWorkspaceAsync("ZZZ");
        await NewItemAsync(stranger.Owner, stranger, "Elsewhere");
        Assert.Equal(1, (await stranger.Owner.GetJsonAsync($"{stranger.Base}/dashboard")).GetProperty("open").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Owner.GetAsync($"{stranger.Base}/dashboard?projectId={other}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Owner.GetAsync($"{c.Base}/dashboard")).StatusCode);
    }

    [Fact]
    public async Task Guests_can_view_the_dashboard_and_their_inbox()
    {
        var c = await NewWorkspaceAsync();
        var guest = await _app.NewUserAsync();
        await JoinAsync(c, guest, "Guest");
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"{c.Base}/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"{c.Base}/notifications")).StatusCode);
    }
}
