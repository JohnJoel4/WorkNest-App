using Microsoft.EntityFrameworkCore;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Common;
using WorkNest.Application.Tenancy;
using WorkNest.Domain.Tenancy;
using WorkNest.Domain.Work;

namespace WorkNest.Application.Work;

public sealed record CountBy(string Name, int Count);
public sealed record WorkloadRow(Guid? UserId, string Name, int Open);
public sealed record TrendPoint(DateOnly Date, int Created, int Completed);
public sealed record DueItem(Guid Id, string Key, string Title, DateOnly DueDate, string? AssigneeName);

public sealed record DashboardDto(
    int Open, int Done, int Overdue, int DueSoon, int Unassigned, int CompletedLast7Days,
    IReadOnlyList<CountBy> ByStatus, IReadOnlyList<CountBy> OpenByPriority, IReadOnlyList<CountBy> OpenByType,
    IReadOnlyList<WorkloadRow> Workload, IReadOnlyList<TrendPoint> Trend, IReadOnlyList<DueItem> OverdueItems);

public sealed class DashboardService(IAppDbContext db, IUserDirectory users, WorkspaceAccess access, TimeProvider clock)
{
    private const int TrendDays = 14;

    public async Task<DashboardDto> GetAsync(Guid? projectId, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Guest);
        if (projectId is { } pid && !await db.Projects.AnyAsync(p => p.Id == pid, ct))
        {
            throw new NotFoundException("Project not found.");
        }

        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var soon = today.AddDays(7);
        var weekAgo = now.AddDays(-7);
        var trendStart = now.UtcDateTime.Date.AddDays(-(TrendDays - 1));

        // Subtasks count as work too, so the dashboard reflects everything that has to be done.
        var items = db.WorkItems.AsNoTracking().Where(i => projectId == null || i.ProjectId == projectId);

        var byStatus = await items.GroupBy(i => i.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var open = items.Where(i => i.Status != WorkItemStatus.Done);
        var byPriority = await open.GroupBy(i => i.Priority).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var byType = await open.GroupBy(i => i.Type).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var overdue = await open.CountAsync(i => i.DueDate != null && i.DueDate < today, ct);
        var dueSoon = await open.CountAsync(i => i.DueDate != null && i.DueDate >= today && i.DueDate <= soon, ct);
        var unassigned = await open.CountAsync(i => i.AssigneeId == null, ct);
        var completedWeek = await items.CountAsync(i => i.CompletedAt != null && i.CompletedAt >= weekAgo, ct);

        var workload = await open.GroupBy(i => i.AssigneeId).Select(g => new { g.Key, Open = g.Count() })
            .OrderByDescending(x => x.Open).Take(10).ToListAsync(ct);
        var names = await users.GetAsync(workload.Where(w => w.Key != null).Select(w => w.Key!.Value), ct);

        var created = await items.Where(i => i.CreatedAt >= trendStart).Select(i => i.CreatedAt).ToListAsync(ct);
        var completed = await items.Where(i => i.CompletedAt != null && i.CompletedAt >= trendStart).Select(i => i.CompletedAt!.Value).ToListAsync(ct);
        var trend = Enumerable.Range(0, TrendDays).Select(offset =>
        {
            var day = trendStart.AddDays(offset);
            return new TrendPoint(
                DateOnly.FromDateTime(day),
                created.Count(c => c.UtcDateTime.Date == day),
                completed.Count(c => c.UtcDateTime.Date == day));
        }).ToList();

        var overdueRows = await (from i in open.Where(i => i.DueDate != null && i.DueDate < today)
                                 join p in db.Projects on i.ProjectId equals p.Id
                                 orderby i.DueDate
                                 select new { i.Id, p.Key, i.Number, i.Title, DueDate = i.DueDate!.Value, i.AssigneeId })
            .Take(5).ToListAsync(ct);
        var overdueNames = await users.GetAsync(overdueRows.Where(r => r.AssigneeId != null).Select(r => r.AssigneeId!.Value).Distinct(), ct);

        return new DashboardDto(
            byStatus.Where(s => s.Key != WorkItemStatus.Done).Sum(s => s.Count),
            byStatus.Where(s => s.Key == WorkItemStatus.Done).Sum(s => s.Count),
            overdue, dueSoon, unassigned, completedWeek,
            Enum.GetValues<WorkItemStatus>().Select(s => new CountBy(s.ToString(), byStatus.FirstOrDefault(x => x.Key == s)?.Count ?? 0)).ToList(),
            Enum.GetValues<Priority>().Select(p => new CountBy(p.ToString(), byPriority.FirstOrDefault(x => x.Key == p)?.Count ?? 0)).ToList(),
            Enum.GetValues<WorkItemType>().Select(t => new CountBy(t.ToString(), byType.FirstOrDefault(x => x.Key == t)?.Count ?? 0)).ToList(),
            workload.Select(w => new WorkloadRow(w.Key, w.Key is { } id && names.TryGetValue(id, out var u) ? u.DisplayName : "Unassigned", w.Open)).ToList(),
            trend,
            overdueRows.Select(r => new DueItem(r.Id, $"{r.Key}-{r.Number}", r.Title, r.DueDate,
                r.AssigneeId is { } a && overdueNames.TryGetValue(a, out var n) ? n.DisplayName : null)).ToList());
    }
}
