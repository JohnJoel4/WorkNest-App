using System.Net;
using System.Text.Json;

namespace WorkNest.IntegrationTests;

public sealed class WorkTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;

    public WorkTests(TestApp app) => _app = app;

    private sealed record Ctx(ApiClient Owner, Guid Ws, string Base)
    {
        public string P(Guid project) => $"{Base}/projects/{project}";
    }

    private async Task<Ctx> NewWorkspaceAsync()
    {
        var owner = await _app.NewUserAsync();
        var ws = (await owner.PostJsonAsync("/api/v1/workspaces", new { name = "Work Co" })).GetProperty("id").GetGuid();
        return new Ctx(owner, ws, $"/api/v1/workspaces/{ws}");
    }

    private static async Task<ApiClient> JoinAsync(Ctx c, ApiClient user, string role)
    {
        await c.Owner.PostJsonAsync($"{c.Base}/invitations", new { email = user.Email, role });
        var link = await user.LastLinkAsync(user.Email, "invitations/accept");
        var token = System.Web.HttpUtility.ParseQueryString(new Uri(link).Query)["token"];
        (await user.PostAsync("/api/v1/invitations/accept", new { token })).EnsureSuccessStatusCode();
        return user;
    }

    private static async Task<Guid> ProjectAsync(Ctx c, string key = "WN") =>
        (await c.Owner.PostJsonAsync($"{c.Base}/projects", new { key, name = $"Project {key}" })).GetProperty("id").GetGuid();

    private static async Task<JsonElement> ItemAsync(ApiClient who, Ctx c, Guid project, object body) =>
        await who.PostJsonAsync($"{c.P(project)}/items", body);

    private static async Task<Guid> UserIdAsync(ApiClient c) => (await c.GetJsonAsync("/api/v1/auth/me")).GetProperty("id").GetGuid();

    [Fact]
    public async Task Project_keys_are_validated_unique_and_admin_only()
    {
        var c = await NewWorkspaceAsync();
        var member = await JoinAsync(c, await _app.NewUserAsync(), "Member");
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsync($"{c.Base}/projects", new { key = "MEM", name = "Nope" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.Owner.PostAsync($"{c.Base}/projects", new { key = "1BAD", name = "Bad key" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.Owner.PostAsync($"{c.Base}/projects", new { key = "TOOLONGKEY", name = "Bad key" })).StatusCode);
        var created = await c.Owner.PostJsonAsync($"{c.Base}/projects", new { key = "web", name = "Website" });
        Assert.Equal("WEB", created.GetProperty("key").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await c.Owner.PostAsync($"{c.Base}/projects", new { key = "WEB", name = "Again" })).StatusCode);
        // Members can read.
        Assert.Equal(1, (await member.GetJsonAsync($"{c.Base}/projects")).GetArrayLength());
    }

    [Fact]
    public async Task Item_numbers_are_sequential_and_unique_under_concurrency()
    {
        var c = await NewWorkspaceAsync();
        var project = await ProjectAsync(c);
        var first = await ItemAsync(c.Owner, c, project, new { type = "Task", title = "First", priority = "Medium" });
        Assert.Equal("WN-1", first.GetProperty("key").GetString());

        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(async i =>
        {
            var response = await c.Owner.PostAsync($"{c.P(project)}/items", new { type = "Task", title = $"Parallel {i}", priority = "Low" });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await ApiClient.JsonAsync(response)).GetProperty("number").GetInt32();
        }));
        Assert.Equal(12, results.Distinct().Count());
        Assert.Equal(Enumerable.Range(2, 12), results.Order());
    }

    [Fact]
    public async Task Subtasks_have_one_level_and_roll_up_to_the_parent()
    {
        var c = await NewWorkspaceAsync();
        var project = await ProjectAsync(c);
        var other = await ProjectAsync(c, "OTH");
        var parent = await ItemAsync(c.Owner, c, project, new { type = "Story", title = "Parent", priority = "High" });
        var parentId = parent.GetProperty("id").GetGuid();
        var sub1 = await ItemAsync(c.Owner, c, project, new { type = "Task", title = "Sub 1", priority = "Low", parentId });
        await ItemAsync(c.Owner, c, project, new { type = "Task", title = "Sub 2", priority = "Low", parentId });

        // Subtask of a subtask and parent from another project are rejected.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.Owner.PostAsync($"{c.P(project)}/items", new { type = "Task", title = "Deep", priority = "Low", parentId = sub1.GetProperty("id").GetGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.Owner.PostAsync($"{c.P(other)}/items", new { type = "Task", title = "Cross", priority = "Low", parentId })).StatusCode);

        await c.Owner.PatchAsync($"{c.Base}/items/{sub1.GetProperty("id").GetGuid()}", new { status = "Done" });
        var detail = await c.Owner.GetJsonAsync($"{c.Base}/items/{parentId}");
        Assert.Equal(2, detail.GetProperty("subtasks").GetArrayLength());
        Assert.Equal(2, detail.GetProperty("item").GetProperty("subtaskCount").GetInt32());
        Assert.Equal(1, detail.GetProperty("item").GetProperty("subtasksDone").GetInt32());

        // Subtasks are hidden from the default list but can be included.
        Assert.Equal(1, (await c.Owner.GetJsonAsync($"{c.P(project)}/items")).GetProperty("total").GetInt32());
        Assert.Equal(3, (await c.Owner.GetJsonAsync($"{c.P(project)}/items?includeSubtasks=true")).GetProperty("total").GetInt32());

        Assert.Equal(HttpStatusCode.NoContent, (await c.Owner.DeleteAsync($"{c.Base}/items/{parentId}")).StatusCode);
        Assert.Equal(0, (await c.Owner.GetJsonAsync($"{c.P(project)}/items?includeSubtasks=true")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Updates_are_recorded_in_the_activity_history()
    {
        var c = await NewWorkspaceAsync();
        var project = await ProjectAsync(c);
        var item = await ItemAsync(c.Owner, c, project, new { type = "Bug", title = "Crash", priority = "Low" });
        var id = item.GetProperty("id").GetGuid();
        var ownerId = await UserIdAsync(c.Owner);

        var updated = await c.Owner.PatchAsync($"{c.Base}/items/{id}", new { status = "InProgress", priority = "Urgent", assigneeId = ownerId, title = "Crash on save" });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var body = await ApiClient.JsonAsync(updated);
        Assert.Equal("InProgress", body.GetProperty("status").GetString());
        Assert.Equal(ownerId, body.GetProperty("assigneeId").GetGuid());

        var kinds = (await c.Owner.GetJsonAsync($"{c.Base}/items/{id}/activity")).EnumerateArray().Select(a => a.GetProperty("kind").GetString()).ToList();
        Assert.Contains("created", kinds);
        Assert.Contains("status_changed", kinds);
        Assert.Contains("priority_changed", kinds);
        Assert.Contains("assigned", kinds);
        Assert.Contains("retitled", kinds);

        // An unchanged value produces no extra entry.
        await c.Owner.PatchAsync($"{c.Base}/items/{id}", new { status = "InProgress" });
        Assert.Equal(kinds.Count, (await c.Owner.GetJsonAsync($"{c.Base}/items/{id}/activity")).GetArrayLength());
        Assert.True((await c.Owner.GetJsonAsync($"{c.P(project)}/activity")).GetArrayLength() >= kinds.Count);

        var cleared = await c.Owner.PatchAsync($"{c.Base}/items/{id}", new { clearAssignee = true, clearDueDate = true });
        Assert.Equal(JsonValueKind.Null, (await ApiClient.JsonAsync(cleared)).GetProperty("assigneeId").ValueKind);
    }

    [Fact]
    public async Task Roles_control_who_can_read_write_and_delete()
    {
        var c = await NewWorkspaceAsync();
        var project = await ProjectAsync(c);
        var guest = await JoinAsync(c, await _app.NewUserAsync(), "Guest");
        var member = await JoinAsync(c, await _app.NewUserAsync(), "Member");
        var other = await JoinAsync(c, await _app.NewUserAsync(), "Member");
        var ownerItem = await ItemAsync(c.Owner, c, project, new { type = "Task", title = "Owner item", priority = "Low" });
        var ownerItemId = ownerItem.GetProperty("id").GetGuid();

        // Guests read but never write.
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"{c.Base}/items/{ownerItemId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.PostAsync($"{c.P(project)}/items", new { type = "Task", title = "Nope", priority = "Low" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.PatchAsync($"{c.Base}/items/{ownerItemId}", new { status = "Done" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.PostAsync($"{c.Base}/items/{ownerItemId}/comments", new { body = "hi" })).StatusCode);

        // Members create and edit; they delete only what they reported.
        var mine = await ItemAsync(member, c, project, new { type = "Task", title = "Member item", priority = "Low" });
        Assert.Equal(HttpStatusCode.OK, (await member.PatchAsync($"{c.Base}/items/{ownerItemId}", new { status = "InReview" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.DeleteAsync($"{c.Base}/items/{ownerItemId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync($"{c.Base}/items/{mine.GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await member.DeleteAsync($"{c.Base}/items/{mine.GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.Owner.DeleteAsync($"{c.Base}/items/{ownerItemId}")).StatusCode);
    }

    [Fact]
    public async Task Workspaces_cannot_see_or_touch_each_others_work()
    {
        var a = await NewWorkspaceAsync();
        var b = await NewWorkspaceAsync();
        var projectA = await ProjectAsync(a);
        var projectB = await ProjectAsync(b);
        var itemA = (await ItemAsync(a.Owner, a, projectA, new { type = "Task", title = "Secret plan", priority = "High" })).GetProperty("id").GetGuid();

        // Wrong workspace route for the same ids: always 404.
        Assert.Equal(HttpStatusCode.NotFound, (await b.Owner.GetAsync($"{b.Base}/items/{itemA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Owner.PatchAsync($"{b.Base}/items/{itemA}", new { status = "Done" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Owner.DeleteAsync($"{b.Base}/items/{itemA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Owner.GetAsync($"{b.Base}/projects/{projectA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Owner.PostAsync($"{b.P(projectA)}/items", new { type = "Task", title = "Inject", priority = "Low" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Owner.GetAsync($"{b.Base}/items/{itemA}/comments")).StatusCode);
        // A user outside workspace A cannot use A's route at all.
        Assert.Equal(HttpStatusCode.NotFound, (await b.Owner.GetAsync($"{a.Base}/items")).StatusCode);

        // Search never leaks across tenants.
        Assert.Equal(0, (await b.Owner.GetJsonAsync($"{b.Base}/items?q=secret")).GetProperty("total").GetInt32());
        Assert.Equal(1, (await a.Owner.GetJsonAsync($"{a.Base}/items?q=secret")).GetProperty("total").GetInt32());

        // A user from another workspace cannot be assigned.
        var outsiderId = await UserIdAsync(b.Owner);
        var bad = await a.Owner.PostAsync($"{a.P(projectA)}/items", new { type = "Task", title = "Bad assignee", priority = "Low", assigneeId = outsiderId });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.NotEqual(Guid.Empty, projectB);
    }

    [Fact]
    public async Task Search_filter_sort_and_paging_work_together()
    {
        var c = await NewWorkspaceAsync();
        var project = await ProjectAsync(c, "SRCH");
        var me = await UserIdAsync(c.Owner);
        await ItemAsync(c.Owner, c, project, new { type = "Bug", title = "Login button broken", priority = "Urgent", assigneeId = me });
        await ItemAsync(c.Owner, c, project, new { type = "Task", title = "Write docs", priority = "Low", description = "Explain the login flow" });
        await ItemAsync(c.Owner, c, project, new { type = "Story", title = "Dark mode", priority = "Medium", dueDate = "2027-01-15" });
        var done = await ItemAsync(c.Owner, c, project, new { type = "Task", title = "Old cleanup", priority = "High" });
        await c.Owner.PatchAsync($"{c.Base}/items/{done.GetProperty("id").GetGuid()}", new { status = "Done" });

        string[] Titles(JsonElement page) => page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()!).ToArray();
        var list = $"{c.Base}/items";

        Assert.Equal(["Login button broken", "Write docs"], Titles(await c.Owner.GetJsonAsync($"{list}?q=LOGIN&sort=number&dir=asc")));
        Assert.Equal(["Login button broken"], Titles(await c.Owner.GetJsonAsync($"{list}?q=srch-1")));
        Assert.Equal(["Old cleanup"], Titles(await c.Owner.GetJsonAsync($"{list}?status=Done")));
        Assert.Equal(2, (await c.Owner.GetJsonAsync($"{list}?status=Todo,Done&type=Task")).GetProperty("total").GetInt32());
        Assert.Equal(["Login button broken"], Titles(await c.Owner.GetJsonAsync($"{list}?type=Bug")));
        Assert.Equal(["Login button broken"], Titles(await c.Owner.GetJsonAsync($"{list}?mine=true")));
        Assert.Equal(3, (await c.Owner.GetJsonAsync($"{list}?unassigned=true")).GetProperty("total").GetInt32());
        Assert.Equal(["Login button broken", "Old cleanup", "Dark mode", "Write docs"], Titles(await c.Owner.GetJsonAsync($"{list}?sort=priority&dir=desc")));
        Assert.Equal(["Write docs", "Dark mode", "Old cleanup", "Login button broken"], Titles(await c.Owner.GetJsonAsync($"{list}?sort=priority&dir=asc")));
        Assert.Equal("Dark mode", Titles(await c.Owner.GetJsonAsync($"{list}?sort=due&dir=asc"))[0]);

        var page2 = await c.Owner.GetJsonAsync($"{list}?sort=number&dir=asc&pageSize=3&page=2");
        Assert.Equal(["Old cleanup"], Titles(page2));
        Assert.Equal(4, page2.GetProperty("total").GetInt32());

        Assert.Equal(HttpStatusCode.BadRequest, (await c.Owner.GetAsync($"{list}?status=Bogus")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.Owner.GetAsync($"{list}?sort=password")).StatusCode);
        // Wildcards in search text are literal.
        Assert.Equal(0, (await c.Owner.GetJsonAsync($"{list}?q=%25")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Comments_follow_author_and_admin_rules()
    {
        var c = await NewWorkspaceAsync();
        var project = await ProjectAsync(c);
        var member = await JoinAsync(c, await _app.NewUserAsync(), "Member");
        var other = await JoinAsync(c, await _app.NewUserAsync(), "Member");
        var item = (await ItemAsync(c.Owner, c, project, new { type = "Task", title = "Discuss", priority = "Low" })).GetProperty("id").GetGuid();
        var url = $"{c.Base}/items/{item}/comments";

        var comment = await member.PostJsonAsync(url, new { body = "First thoughts" });
        var id = comment.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await member.PostAsync(url, new { body = "   " })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PutAsync($"{c.Base}/comments/{id}", new { body = "hijack" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync($"{c.Base}/comments/{id}")).StatusCode);
        var edited = await member.PutAsync($"{c.Base}/comments/{id}", new { body = "Revised" });
        Assert.NotEqual(JsonValueKind.Null, (await ApiClient.JsonAsync(edited)).GetProperty("editedAt").ValueKind);

        var listed = await other.GetJsonAsync(url);
        Assert.Equal("Revised", listed[0].GetProperty("body").GetString());
        Assert.Contains("commented", (await c.Owner.GetJsonAsync($"{c.Base}/items/{item}/activity")).EnumerateArray().Select(a => a.GetProperty("kind").GetString()));

        Assert.Equal(HttpStatusCode.NoContent, (await c.Owner.DeleteAsync($"{c.Base}/comments/{id}")).StatusCode); // admin override
        Assert.Equal(0, (await member.GetJsonAsync(url)).GetArrayLength());
    }

    [Fact]
    public async Task Archived_projects_are_read_only_and_deleting_a_project_removes_its_work()
    {
        var c = await NewWorkspaceAsync();
        var project = await ProjectAsync(c);
        var item = (await ItemAsync(c.Owner, c, project, new { type = "Task", title = "Keep", priority = "Low" })).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await c.Owner.PutAsync(c.P(project), new { name = "Project WN", status = "Archived" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.Owner.PostAsync($"{c.P(project)}/items", new { type = "Task", title = "Late", priority = "Low" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.Owner.PatchAsync($"{c.Base}/items/{item}", new { status = "Done" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.Owner.PostAsync($"{c.Base}/items/{item}/comments", new { body = "late" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.Owner.GetAsync($"{c.Base}/items/{item}")).StatusCode); // still readable
        Assert.Equal(0, (await c.Owner.GetJsonAsync($"{c.Base}/projects")).GetArrayLength());
        Assert.Equal(1, (await c.Owner.GetJsonAsync($"{c.Base}/projects?includeArchived=true")).GetArrayLength());

        Assert.Equal(HttpStatusCode.NoContent, (await c.Owner.DeleteAsync(c.P(project))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.Owner.GetAsync($"{c.Base}/items/{item}")).StatusCode);
    }

    [Fact]
    public async Task Removing_a_member_unassigns_their_items_and_deleting_the_workspace_removes_everything()
    {
        var c = await NewWorkspaceAsync();
        var project = await ProjectAsync(c);
        var member = await JoinAsync(c, await _app.NewUserAsync(), "Member");
        var memberId = await UserIdAsync(member);
        var item = (await ItemAsync(c.Owner, c, project, new { type = "Task", title = "Assigned", priority = "Low", assigneeId = memberId })).GetProperty("id").GetGuid();
        await member.PostJsonAsync($"{c.Base}/items/{item}/comments", new { body = "on it" });

        Assert.Equal(HttpStatusCode.NoContent, (await c.Owner.DeleteAsync($"{c.Base}/members/{memberId}")).StatusCode);
        var detail = await c.Owner.GetJsonAsync($"{c.Base}/items/{item}");
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("item").GetProperty("assigneeId").ValueKind);

        Assert.Equal(HttpStatusCode.NoContent, (await c.Owner.DeleteAsync(c.Base)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.Owner.GetAsync($"{c.Base}/projects")).StatusCode);
    }
}
