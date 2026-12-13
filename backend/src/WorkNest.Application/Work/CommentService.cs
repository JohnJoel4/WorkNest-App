using Microsoft.EntityFrameworkCore;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Common;
using WorkNest.Application.Tenancy;
using WorkNest.Domain.Tenancy;
using WorkNest.Domain.Work;

namespace WorkNest.Application.Work;

public sealed class CommentService(IAppDbContext db, IUserDirectory users, WorkspaceAccess access, TimeProvider clock, WorkItemService items, NotificationService notifications)
{
    public async Task<IReadOnlyList<CommentDto>> ListAsync(Guid itemId, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Guest);
        if (!await db.WorkItems.AnyAsync(i => i.Id == itemId, ct)) throw new NotFoundException("Work item not found.");
        var comments = await db.Comments.AsNoTracking().Where(c => c.WorkItemId == itemId).OrderBy(c => c.CreatedAt).ToListAsync(ct);
        var names = await users.GetAsync(comments.Select(c => c.AuthorId).Distinct(), ct);
        return comments.Select(c => ToDto(c, names)).ToList();
    }

    public async Task<CommentDto> AddAsync(Guid itemId, string body, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Member);
        var item = await db.WorkItems.FirstOrDefaultAsync(i => i.Id == itemId, ct) ?? throw new NotFoundException("Work item not found.");
        await EnsureWritableAsync(item.ProjectId, ct);
        var comment = new Comment
        {
            Id = Guid.NewGuid(),
            WorkspaceId = access.WorkspaceId,
            WorkItemId = itemId,
            AuthorId = access.UserId,
            Body = ValidateBody(body),
            CreatedAt = clock.GetUtcNow(),
        };
        db.Comments.Add(comment);
        items.Log(item, "commented", null);
        var key = await (from p in db.Projects where p.Id == item.ProjectId select p.Key).FirstAsync(ct);
        await notifications.QueueAsync(item, "commented", $"New comment on {key}-{item.Number}: {item.Title}", [item.ReporterId, item.AssigneeId], ct);
        item.UpdatedAt = comment.CreatedAt;
        await db.SaveChangesAsync(ct);
        return ToDto(comment, await users.GetAsync([comment.AuthorId], ct));
    }

    public async Task<CommentDto> EditAsync(Guid commentId, string body, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Member);
        var comment = await db.Comments.FirstOrDefaultAsync(c => c.Id == commentId, ct) ?? throw new NotFoundException("Comment not found.");
        if (comment.AuthorId != access.UserId)
        {
            throw new ForbiddenException("You can only edit your own comments.");
        }

        var item = await db.WorkItems.AsNoTracking().FirstAsync(i => i.Id == comment.WorkItemId, ct);
        await EnsureWritableAsync(item.ProjectId, ct);
        comment.Body = ValidateBody(body);
        comment.EditedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return ToDto(comment, await users.GetAsync([comment.AuthorId], ct));
    }

    public async Task DeleteAsync(Guid commentId, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Member);
        var comment = await db.Comments.FirstOrDefaultAsync(c => c.Id == commentId, ct) ?? throw new NotFoundException("Comment not found.");
        if (comment.AuthorId != access.UserId && !access.Role.AtLeast(WorkspaceRole.Admin))
        {
            throw new ForbiddenException("Only the author or an admin can delete a comment.");
        }

        var item = await db.WorkItems.AsNoTracking().FirstAsync(i => i.Id == comment.WorkItemId, ct);
        await EnsureWritableAsync(item.ProjectId, ct);
        db.Comments.Remove(comment);
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureWritableAsync(Guid projectId, CancellationToken ct)
    {
        if (await db.Projects.AsNoTracking().AnyAsync(p => p.Id == projectId && p.Status == ProjectStatus.Archived, ct))
        {
            throw new ConflictException("project_archived", "This project is archived and read-only.");
        }
    }

    private static string ValidateBody(string? body)
    {
        body = body?.Trim() ?? string.Empty;
        return body.Length is < 1 or > 10000 ? throw ValidationException.For("body", "Must be between 1 and 10000 characters.") : body;
    }

    private static CommentDto ToDto(Comment c, IReadOnlyDictionary<Guid, UserSummary> names) =>
        new(c.Id, c.WorkItemId, c.AuthorId, names.TryGetValue(c.AuthorId, out var n) ? n.DisplayName : "Former member", c.Body, c.CreatedAt, c.EditedAt);
}
