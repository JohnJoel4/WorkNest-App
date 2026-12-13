using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Billing;
using WorkNest.Application.Common;
using WorkNest.Application.Tenancy;
using WorkNest.Domain.Tenancy;
using WorkNest.Domain.Work;

namespace WorkNest.Application.Work;

public sealed partial class WorkItemService(IAppDbContext db, IUserDirectory users, WorkspaceAccess access, TimeProvider clock, NotificationService notifications, EntitlementService entitlements)
{
    private sealed class Row
    {
        public WorkItem Item { get; init; } = null!;
        public string ProjectKey { get; init; } = string.Empty;
    }

    [GeneratedRegex(@"^([A-Za-z][A-Za-z0-9]{1,5})-(\d{1,9})$")]
    private static partial Regex KeyPattern();

    private IQueryable<Row> Rows() =>
        from i in db.WorkItems.AsNoTracking()
        join p in db.Projects on i.ProjectId equals p.Id
        select new Row { Item = i, ProjectKey = p.Key };

    // ---- queries -------------------------------------------------------------------------------------------

    public async Task<PagedResult<WorkItemDto>> SearchAsync(ItemQuery q, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Guest);
        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.PageSize, 1, 100);
        var rows = Rows();

        if (q.ProjectId is { } projectId) rows = rows.Where(x => x.Item.ProjectId == projectId);
        if (!q.IncludeSubtasks) rows = rows.Where(x => x.Item.ParentId == null);
        if (q.Statuses is { Count: > 0 } statuses) rows = rows.Where(x => statuses.Contains(x.Item.Status));
        if (q.Type is { } type) rows = rows.Where(x => x.Item.Type == type);
        if (q.Priority is { } priority) rows = rows.Where(x => x.Item.Priority == priority);
        if (q.AssignedToMe)
        {
            var me = access.UserId;
            rows = rows.Where(x => x.Item.AssigneeId == me);
        }
        else if (q.Unassigned) rows = rows.Where(x => x.Item.AssigneeId == null);
        else if (q.AssigneeId is { } assignee) rows = rows.Where(x => x.Item.AssigneeId == assignee);

        var text = q.Text?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            var key = KeyPattern().Match(text);
            if (key.Success)
            {
                var projectKey = key.Groups[1].Value.ToUpperInvariant();
                var number = int.Parse(key.Groups[2].Value, CultureInfo.InvariantCulture);
                rows = rows.Where(x => x.ProjectKey == projectKey && x.Item.Number == number);
            }
            else
            {
                var lowered = text.ToLowerInvariant();
#pragma warning disable CA1862 // EF Core translates ToLower().Contains(); the StringComparison overload is not translatable.
                rows = rows.Where(x => x.Item.Title.ToLower().Contains(lowered)
                    || (x.Item.Description != null && x.Item.Description.ToLower().Contains(lowered)));
#pragma warning restore CA1862
            }
        }

        var total = await rows.CountAsync(ct);
        var pageRows = await Order(rows, q.Sort, q.Descending).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new PagedResult<WorkItemDto>(await ToDtosAsync(pageRows, ct), total, page, size);
    }

    private static IOrderedQueryable<Row> Order(IQueryable<Row> rows, string? sort, bool desc)
    {
        // Enums are stored as text, so rank them explicitly to sort by meaning rather than alphabetically.
        IOrderedQueryable<Row> ordered = (sort ?? "created").ToLowerInvariant() switch
        {
            "priority" => desc
                ? rows.OrderBy(x => x.Item.Priority == Priority.Urgent ? 0 : x.Item.Priority == Priority.High ? 1 : x.Item.Priority == Priority.Medium ? 2 : 3)
                : rows.OrderBy(x => x.Item.Priority == Priority.Urgent ? 3 : x.Item.Priority == Priority.High ? 2 : x.Item.Priority == Priority.Medium ? 1 : 0),
            "status" => desc
                ? rows.OrderByDescending(x => x.Item.Status == WorkItemStatus.Todo ? 0 : x.Item.Status == WorkItemStatus.InProgress ? 1 : x.Item.Status == WorkItemStatus.InReview ? 2 : 3)
                : rows.OrderBy(x => x.Item.Status == WorkItemStatus.Todo ? 0 : x.Item.Status == WorkItemStatus.InProgress ? 1 : x.Item.Status == WorkItemStatus.InReview ? 2 : 3),
            "due" => desc
                ? rows.OrderBy(x => x.Item.DueDate == null).ThenByDescending(x => x.Item.DueDate)
                : rows.OrderBy(x => x.Item.DueDate == null).ThenBy(x => x.Item.DueDate),
            "title" => desc ? rows.OrderByDescending(x => x.Item.Title) : rows.OrderBy(x => x.Item.Title),
            "updated" => desc ? rows.OrderByDescending(x => x.Item.UpdatedAt) : rows.OrderBy(x => x.Item.UpdatedAt),
            "number" => desc ? rows.OrderByDescending(x => x.Item.Number) : rows.OrderBy(x => x.Item.Number),
            _ => desc ? rows.OrderByDescending(x => x.Item.CreatedAt) : rows.OrderBy(x => x.Item.CreatedAt),
        };
        return ordered.ThenBy(x => x.Item.Id);
    }

    public async Task<WorkItemDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Guest);
        var row = await Rows().FirstOrDefaultAsync(x => x.Item.Id == id, ct) ?? throw new NotFoundException("Work item not found.");
        var subRows = await Rows().Where(x => x.Item.ParentId == id).OrderBy(x => x.Item.Number).ToListAsync(ct);
        Row? parentRow = row.Item.ParentId is { } pid ? await Rows().FirstOrDefaultAsync(x => x.Item.Id == pid, ct) : null;

        var all = new List<Row> { row };
        all.AddRange(subRows);
        if (parentRow is not null) all.Add(parentRow);
        var dtos = await ToDtosAsync(all, ct);
        var names = await users.GetAsync([row.Item.ReporterId], ct);
        return new WorkItemDetailDto(
            dtos[0],
            row.Item.Description,
            names.TryGetValue(row.Item.ReporterId, out var reporter) ? reporter.DisplayName : null,
            parentRow is null ? null : dtos[^1],
            dtos.Skip(1).Take(subRows.Count).ToList());
    }

    // ---- commands ------------------------------------------------------------------------------------------

    public async Task<WorkItemDto> CreateAsync(Guid projectId, CreateItemInput input, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Member);
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException("Project not found.");
        EnsureActive(project);
        await using var exclusive = await db.BeginExclusiveAsync(access.WorkspaceId, ct);
        await entitlements.EnsureCanCreateItemAsync(access.WorkspaceId, ct);
        var title = ValidateTitle(input.Title);
        var description = ValidateDescription(input.Description);
        await EnsureAssigneeAsync(input.AssigneeId, ct);

        WorkItem? parent = null;
        if (input.ParentId is { } parentId)
        {
            parent = await db.WorkItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == parentId && i.ProjectId == projectId, ct)
                ?? throw ValidationException.For("parentId", "The parent item was not found in this project.");
            if (parent.ParentId is not null)
            {
                throw ValidationException.For("parentId", "Subtasks cannot have their own subtasks.");
            }
        }

        var now = clock.GetUtcNow();
        var item = new WorkItem
        {
            Id = Guid.NewGuid(),
            WorkspaceId = access.WorkspaceId,
            ProjectId = projectId,
            Number = await db.ReserveItemNumberAsync(projectId, ct),
            Type = input.Type,
            Title = title,
            Description = description,
            Status = WorkItemStatus.Todo,
            Priority = input.Priority,
            AssigneeId = input.AssigneeId,
            ReporterId = access.UserId,
            ParentId = parent?.Id,
            DueDate = input.DueDate,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.WorkItems.Add(item);
        Log(item, "created", $"{project.Key}-{item.Number}");
        if (parent is not null)
        {
            Log(parent, "subtask_added", $"{project.Key}-{item.Number} {title}");
        }

        await notifications.QueueAsync(item, "assigned", $"{project.Key}-{item.Number} was assigned to you: {title}", [item.AssigneeId], ct);
        await db.SaveChangesAsync(ct);
        await exclusive.CommitAsync(ct);
        return (await ToDtosAsync([new Row { Item = item, ProjectKey = project.Key }], ct))[0];
    }

    public async Task<WorkItemDto> UpdateAsync(Guid id, UpdateItemInput input, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Member);
        var item = await db.WorkItems.FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException("Work item not found.");
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == item.ProjectId, ct);
        EnsureActive(project);

        if (input.Title is not null)
        {
            var title = ValidateTitle(input.Title);
            if (title != item.Title)
            {
                Log(item, "retitled", $"{item.Title} → {title}");
                item.Title = title;
            }
        }

        if (input.Description is not null) item.Description = ValidateDescription(input.Description);
        if (input.Type is { } type) item.Type = type;
        if (input.Status is { } status && status != item.Status)
        {
            Log(item, "status_changed", $"{item.Status} → {status}");
            await notifications.QueueAsync(item, "status_changed", $"{project.Key}-{item.Number} moved to {status}: {item.Title}", [item.ReporterId, item.AssigneeId], ct);
            item.CompletedAt = status == WorkItemStatus.Done ? clock.GetUtcNow() : null;
            item.Status = status;
        }

        if (input.Priority is { } priority && priority != item.Priority)
        {
            Log(item, "priority_changed", $"{item.Priority} → {priority}");
            item.Priority = priority;
        }

        if (input.ClearAssignee && item.AssigneeId is not null)
        {
            Log(item, "assigned", "Unassigned");
            item.AssigneeId = null;
        }
        else if (input.AssigneeId is { } assignee && assignee != item.AssigneeId)
        {
            await EnsureAssigneeAsync(assignee, ct);
            var name = (await users.GetAsync([assignee], ct)).TryGetValue(assignee, out var u) ? u.DisplayName : "Unknown";
            Log(item, "assigned", name);
            await notifications.QueueAsync(item, "assigned", $"{project.Key}-{item.Number} was assigned to you: {item.Title}", [assignee], ct);
            item.AssigneeId = assignee;
        }

        if (input.ClearDueDate) item.DueDate = null;
        else if (input.DueDate is { } due) item.DueDate = due;

        item.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return (await ToDtosAsync([new Row { Item = item, ProjectKey = project.Key }], ct))[0];
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Member);
        var item = await db.WorkItems.FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException("Work item not found.");
        if (!access.Role.AtLeast(WorkspaceRole.Admin) && item.ReporterId != access.UserId)
        {
            throw new ForbiddenException("Only admins or the reporter can delete a work item.");
        }

        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == item.ProjectId, ct);
        EnsureActive(project);
        db.WorkItems.Remove(item); // subtasks, comments and activity cascade in the database
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ActivityDto>> ActivityAsync(Guid? itemId, Guid? projectId, int take, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Guest);
        var query = db.Activity.AsNoTracking().AsQueryable();
        if (itemId is { } i) query = query.Where(a => a.WorkItemId == i);
        if (projectId is { } p) query = query.Where(a => a.ProjectId == p);
        var entries = await (from a in query
                             join w in db.WorkItems on a.WorkItemId equals w.Id
                             join pr in db.Projects on a.ProjectId equals pr.Id
                             orderby a.CreatedAt descending
                             select new { Entry = a, w.Number, pr.Key })
            .Take(Math.Clamp(take, 1, 100)).ToListAsync(ct);
        var names = await users.GetAsync(entries.Select(e => e.Entry.ActorId).Distinct(), ct);
        return entries.Select(e => new ActivityDto(
            e.Entry.Id, e.Entry.WorkItemId, $"{e.Key}-{e.Number}", e.Entry.ActorId,
            names.TryGetValue(e.Entry.ActorId, out var n) ? n.DisplayName : "Former member",
            e.Entry.Kind, e.Entry.Detail, e.Entry.CreatedAt)).ToList();
    }

    // ---- helpers -------------------------------------------------------------------------------------------

    internal void Log(WorkItem item, string kind, string? detail) =>
        db.Activity.Add(new ActivityEntry
        {
            Id = Guid.NewGuid(),
            WorkspaceId = access.WorkspaceId,
            ProjectId = item.ProjectId,
            WorkItemId = item.Id,
            ActorId = access.UserId,
            Kind = kind,
            Detail = detail is { Length: > 1000 } ? detail[..1000] : detail,
            CreatedAt = clock.GetUtcNow(),
        });

    private static void EnsureActive(Project project)
    {
        if (project.Status == ProjectStatus.Archived)
        {
            throw new ConflictException("project_archived", "This project is archived and read-only.");
        }
    }

    private async Task EnsureAssigneeAsync(Guid? assigneeId, CancellationToken ct)
    {
        if (assigneeId is { } id && !await db.Memberships.AnyAsync(m => m.WorkspaceId == access.WorkspaceId && m.UserId == id, ct))
        {
            throw ValidationException.For("assigneeId", "The assignee is not a member of this workspace.");
        }
    }

    private static string ValidateTitle(string? title)
    {
        title = title?.Trim() ?? string.Empty;
        return title.Length is < 1 or > 200 ? throw ValidationException.For("title", "Must be between 1 and 200 characters.") : title;
    }

    private static string? ValidateDescription(string? description)
    {
        description = description?.Trim();
        if (string.IsNullOrEmpty(description))
        {
            return null;
        }

        return description.Length > 20000 ? throw ValidationException.For("description", "Must be at most 20000 characters.") : description;
    }

    private async Task<List<WorkItemDto>> ToDtosAsync(List<Row> rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Item.Id).ToList();
        var subtaskStats = await db.WorkItems.AsNoTracking()
            .Where(i => i.ParentId != null && ids.Contains(i.ParentId.Value))
            .GroupBy(i => i.ParentId!.Value)
            .Select(g => new { g.Key, Total = g.Count(), Done = g.Count(i => i.Status == WorkItemStatus.Done) })
            .ToDictionaryAsync(x => x.Key, ct);
        var names = await users.GetAsync(rows.Where(r => r.Item.AssigneeId != null).Select(r => r.Item.AssigneeId!.Value).Distinct(), ct);
        return rows.Select(r =>
        {
            var i = r.Item;
            subtaskStats.TryGetValue(i.Id, out var s);
            return new WorkItemDto(
                i.Id, i.ProjectId, r.ProjectKey, i.Number, $"{r.ProjectKey}-{i.Number}", i.Type, i.Title, i.Status, i.Priority,
                i.AssigneeId, i.AssigneeId is { } a && names.TryGetValue(a, out var n) ? n.DisplayName : null,
                i.ReporterId, i.ParentId, i.DueDate, s?.Total ?? 0, s?.Done ?? 0, i.CreatedAt, i.UpdatedAt);
        }).ToList();
    }
}
