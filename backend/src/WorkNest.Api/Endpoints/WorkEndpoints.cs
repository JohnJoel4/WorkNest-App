using WorkNest.Api.Contracts;
using WorkNest.Api.Http;
using WorkNest.Application.Common;
using WorkNest.Application.Work;
using WorkNest.Domain.Work;

namespace WorkNest.Api.Endpoints;

public static class WorkEndpoints
{
    public static void MapWorkEndpoints(this RouteGroupBuilder api)
    {
        var ws = api.MapGroup("/workspaces/{workspaceId:guid}").RequireAuthorization().AddEndpointFilter<WorkspaceScopeFilter>();

        ws.MapGet("/projects", (bool? includeArchived, ProjectService s, CancellationToken ct) => s.ListAsync(includeArchived == true, ct));
        ws.MapPost("/projects", async (CreateProjectRequest r, ProjectService s, CancellationToken ct) =>
            Results.Created("", await s.CreateAsync(Rules.Required(r.Key, "key", 12), Rules.Text(r.Name, "name", 2, 100), r.Description, ct)));
        ws.MapGet("/projects/{projectId:guid}", (Guid projectId, ProjectService s, CancellationToken ct) => s.GetAsync(projectId, ct));
        ws.MapPut("/projects/{projectId:guid}", (Guid projectId, UpdateProjectRequest r, ProjectService s, CancellationToken ct) =>
            s.UpdateAsync(projectId, Rules.Text(r.Name, "name", 2, 100), r.Description, r.Status, ct));
        ws.MapDelete("/projects/{projectId:guid}", async (Guid projectId, ProjectService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(projectId, ct);
            return Results.NoContent();
        });
        ws.MapGet("/projects/{projectId:guid}/activity", (Guid projectId, WorkItemService s, CancellationToken ct) => s.ActivityAsync(null, projectId, 50, ct));

        ws.MapGet("/dashboard", (Guid? projectId, DashboardService s, CancellationToken ct) => s.GetAsync(projectId, ct));

        ws.MapGet("/notifications", (bool? unread, NotificationService s, CancellationToken ct) => s.ListAsync(unread == true, 50, ct));
        ws.MapPost("/notifications/{id:guid}/read", async (Guid id, NotificationService s, CancellationToken ct) =>
        {
            await s.MarkReadAsync(id, ct);
            return Results.NoContent();
        });
        ws.MapPost("/notifications/read-all", async (NotificationService s, CancellationToken ct) =>
        {
            await s.MarkAllReadAsync(ct);
            return Results.NoContent();
        });

        ws.MapGet("/items", (HttpContext http, WorkItemService s, CancellationToken ct) => s.SearchAsync(ParseQuery(http.Request.Query, null), ct));
        ws.MapGet("/projects/{projectId:guid}/items", (Guid projectId, HttpContext http, WorkItemService s, CancellationToken ct) =>
            s.SearchAsync(ParseQuery(http.Request.Query, projectId), ct));
        ws.MapPost("/projects/{projectId:guid}/items", async (Guid projectId, CreateItemRequest r, WorkItemService s, CancellationToken ct) =>
            Results.Created("", await s.CreateAsync(projectId, new CreateItemInput(r.Type, r.Title ?? string.Empty, r.Description, r.Priority, r.AssigneeId, r.DueDate, r.ParentId), ct)));
        ws.MapGet("/items/{itemId:guid}", (Guid itemId, WorkItemService s, CancellationToken ct) => s.GetAsync(itemId, ct));
        ws.MapPatch("/items/{itemId:guid}", (Guid itemId, UpdateItemRequest r, WorkItemService s, CancellationToken ct) =>
            s.UpdateAsync(itemId, new UpdateItemInput(r.Title, r.Description, r.Type, r.Status, r.Priority, r.AssigneeId, r.ClearAssignee, r.DueDate, r.ClearDueDate), ct));
        ws.MapDelete("/items/{itemId:guid}", async (Guid itemId, WorkItemService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(itemId, ct);
            return Results.NoContent();
        });
        ws.MapGet("/items/{itemId:guid}/activity", (Guid itemId, WorkItemService s, CancellationToken ct) => s.ActivityAsync(itemId, null, 100, ct));

        ws.MapGet("/items/{itemId:guid}/comments", (Guid itemId, CommentService s, CancellationToken ct) => s.ListAsync(itemId, ct));
        ws.MapPost("/items/{itemId:guid}/comments", async (Guid itemId, CommentRequest r, CommentService s, CancellationToken ct) =>
            Results.Created("", await s.AddAsync(itemId, r.Body ?? string.Empty, ct)));
        ws.MapPut("/comments/{commentId:guid}", (Guid commentId, CommentRequest r, CommentService s, CancellationToken ct) => s.EditAsync(commentId, r.Body ?? string.Empty, ct));
        ws.MapDelete("/comments/{commentId:guid}", async (Guid commentId, CommentService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(commentId, ct);
            return Results.NoContent();
        });
    }

    private static ItemQuery ParseQuery(IQueryCollection q, Guid? projectId)
    {
        T? Enum<T>(string name) where T : struct, Enum
        {
            var raw = q[name].ToString();
            if (string.IsNullOrEmpty(raw)) return null;
            return System.Enum.TryParse<T>(raw, true, out var value) && System.Enum.IsDefined(value)
                ? value
                : throw ValidationException.For(name, $"Unknown {name} '{raw}'.");
        }

        Guid? GuidOf(string name) =>
            string.IsNullOrEmpty(q[name]) ? null
            : Guid.TryParse(q[name], out var g) ? g : throw ValidationException.For(name, "Must be a valid id.");

        int IntOf(string name, int fallback) =>
            string.IsNullOrEmpty(q[name]) ? fallback
            : int.TryParse(q[name], out var n) ? n : throw ValidationException.For(name, "Must be a number.");

        var statuses = q["status"].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => System.Enum.TryParse<WorkItemStatus>(s, true, out var v) && System.Enum.IsDefined(v) ? v : throw ValidationException.For("status", $"Unknown status '{s}'."))
            .ToList();
        var text = q["q"].ToString();
        if (text.Length > 200) throw ValidationException.For("q", "Search text is too long.");
        var sort = q["sort"].ToString();
        if (sort.Length > 0 && !new[] { "created", "updated", "priority", "status", "due", "title", "number" }.Contains(sort.ToLowerInvariant()))
        {
            throw ValidationException.For("sort", $"Unknown sort '{sort}'.");
        }

        return new ItemQuery
        {
            ProjectId = projectId ?? GuidOf("projectId"),
            Statuses = statuses,
            Type = Enum<WorkItemType>("type"),
            Priority = Enum<Priority>("priority"),
            AssigneeId = GuidOf("assigneeId"),
            Unassigned = q["unassigned"] == "true",
            AssignedToMe = q["mine"] == "true",
            IncludeSubtasks = q["includeSubtasks"] == "true",
            Text = text,
            Sort = sort.Length == 0 ? "created" : sort,
            Descending = !string.Equals(q["dir"], "asc", StringComparison.OrdinalIgnoreCase),
            Page = IntOf("page", 1),
            PageSize = IntOf("pageSize", 25),
        };
    }
}
