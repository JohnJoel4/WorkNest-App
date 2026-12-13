using Microsoft.EntityFrameworkCore;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Common;
using WorkNest.Application.Tenancy;
using WorkNest.Domain.Tenancy;
using WorkNest.Domain.Work;

namespace WorkNest.Application.Work;

public sealed record NotificationDto(Guid Id, string Kind, string Message, Guid WorkItemId, string ItemKey, string? ActorName, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);

public sealed record NotificationList(IReadOnlyList<NotificationDto> Items, int Unread);

public sealed class NotificationService(IAppDbContext db, IUserDirectory users, WorkspaceAccess access, TimeProvider clock)
{
    /// <summary>
    /// Queues notifications (saved with the caller's SaveChanges). The actor never notifies themselves and
    /// recipients who are no longer workspace members are skipped.
    /// </summary>
    public async Task QueueAsync(WorkItem item, string kind, string message, IEnumerable<Guid?> recipients, CancellationToken ct)
    {
        var ids = recipients.Where(r => r is not null && r != access.UserId).Select(r => r!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var members = await db.Memberships.AsNoTracking()
            .Where(m => m.WorkspaceId == access.WorkspaceId && ids.Contains(m.UserId)).Select(m => m.UserId).ToListAsync(ct);
        foreach (var userId in members)
        {
            db.Notifications.Add(new Notification
            {
                Id = Guid.NewGuid(),
                WorkspaceId = access.WorkspaceId,
                UserId = userId,
                ActorId = access.UserId,
                WorkItemId = item.Id,
                Kind = kind,
                Message = message.Length > 500 ? message[..500] : message,
                CreatedAt = clock.GetUtcNow(),
            });
        }
    }

    public async Task<NotificationList> ListAsync(bool unreadOnly, int take, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Guest);
        var me = access.UserId;
        var mine = db.Notifications.AsNoTracking().Where(n => n.UserId == me);
        var unread = await mine.CountAsync(n => n.ReadAt == null, ct);
        var rows = await (from n in (unreadOnly ? mine.Where(n => n.ReadAt == null) : mine)
                          join i in db.WorkItems on n.WorkItemId equals i.Id
                          join p in db.Projects on i.ProjectId equals p.Id
                          orderby n.CreatedAt descending
                          select new { Notification = n, Key = p.Key, i.Number })
            .Take(Math.Clamp(take, 1, 100)).ToListAsync(ct);
        var names = await users.GetAsync(rows.Where(r => r.Notification.ActorId != null).Select(r => r.Notification.ActorId!.Value).Distinct(), ct);
        var items = rows.Select(r => new NotificationDto(
            r.Notification.Id, r.Notification.Kind, r.Notification.Message, r.Notification.WorkItemId, $"{r.Key}-{r.Number}",
            r.Notification.ActorId is { } a && names.TryGetValue(a, out var u) ? u.DisplayName : null,
            r.Notification.CreatedAt, r.Notification.ReadAt)).ToList();
        return new NotificationList(items, unread);
    }

    public async Task MarkReadAsync(Guid id, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Guest);
        var me = access.UserId;
        var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == me, ct) ?? throw new NotFoundException("Notification not found.");
        n.ReadAt ??= clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
    }

    public async Task MarkAllReadAsync(CancellationToken ct)
    {
        access.Require(WorkspaceRole.Guest);
        var me = access.UserId;
        var now = clock.GetUtcNow();
        await db.Notifications.Where(n => n.UserId == me && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
    }
}
