using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Common;
using WorkNest.Domain.Tenancy;

namespace WorkNest.Application.Tenancy;

public sealed partial class WorkspaceService(
    IAppDbContext db, ICurrentUser user, WorkspaceAccess access, TimeProvider clock)
{
    public async Task<WorkspaceDto> CreateAsync(string name, CancellationToken ct)
    {
        name = ValidateName(name);
        var now = clock.GetUtcNow();
        var workspace = new Workspace
        {
            Id = Guid.NewGuid(),
            Name = name,
            Slug = await UniqueSlugAsync(name, ct),
            CreatedByUserId = user.UserId,
            CreatedAt = now,
        };
        db.Workspaces.Add(workspace);
        db.Memberships.Add(new Membership
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspace.Id,
            UserId = user.UserId,
            Role = WorkspaceRole.Owner,
            CreatedAt = now,
        });
        await db.SaveChangesAsync(ct);
        return new WorkspaceDto(workspace.Id, workspace.Name, workspace.Slug, WorkspaceRole.Owner, workspace.CreatedAt);
    }

    public async Task<IReadOnlyList<WorkspaceDto>> ListMineAsync(CancellationToken ct)
    {
        var userId = user.UserId;
        return await db.Memberships
            .Where(m => m.UserId == userId)
            .Join(db.Workspaces, m => m.WorkspaceId, w => w.Id, (m, w) => new { m.Role, Workspace = w })
            .OrderBy(x => x.Workspace.Name)
            .Select(x => new WorkspaceDto(x.Workspace.Id, x.Workspace.Name, x.Workspace.Slug, x.Role, x.Workspace.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<WorkspaceDto> GetCurrentAsync(CancellationToken ct)
    {
        var id = access.WorkspaceId;
        var role = access.Role;
        var w = await db.Workspaces.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException();
        return new WorkspaceDto(w.Id, w.Name, w.Slug, role, w.CreatedAt);
    }

    public async Task<WorkspaceDto> RenameAsync(string name, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        name = ValidateName(name);
        var id = access.WorkspaceId;
        var w = await db.Workspaces.FirstAsync(x => x.Id == id, ct);
        w.Name = name;
        await db.SaveChangesAsync(ct);
        return new WorkspaceDto(w.Id, w.Name, w.Slug, access.Role, w.CreatedAt);
    }

    /// <summary>Deletes the workspace and, through database cascades, everything it owns.</summary>
    public async Task DeleteAsync(CancellationToken ct)
    {
        access.Require(WorkspaceRole.Owner);
        var id = access.WorkspaceId;
        await db.Workspaces.Where(w => w.Id == id).ExecuteDeleteAsync(ct);
    }

    private static string ValidateName(string? name)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length is < 2 or > 80)
        {
            throw ValidationException.For("name", "Name must be between 2 and 80 characters.");
        }

        return name;
    }

    private async Task<string> UniqueSlugAsync(string name, CancellationToken ct)
    {
        var baseSlug = NonSlugChars().Replace(name.ToLowerInvariant(), "-").Trim('-');
        if (baseSlug.Length == 0)
        {
            baseSlug = "workspace";
        }

        baseSlug = baseSlug.Length > 40 ? baseSlug[..40].TrimEnd('-') : baseSlug;
        var slug = baseSlug;
        for (var i = 2; await db.Workspaces.AnyAsync(w => w.Slug == slug, ct); i++)
        {
            slug = $"{baseSlug}-{i}";
        }

        return slug;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlugChars();
}
