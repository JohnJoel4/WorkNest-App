using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Billing;
using WorkNest.Application.Common;
using WorkNest.Application.Tenancy;
using WorkNest.Domain.Tenancy;
using WorkNest.Domain.Work;

namespace WorkNest.Application.Work;

public sealed partial class ProjectService(IAppDbContext db, WorkspaceAccess access, TimeProvider clock, EntitlementService entitlements)
{
    [GeneratedRegex("^[A-Z][A-Z0-9]{1,5}$")]
    private static partial Regex KeyPattern();

    public async Task<IReadOnlyList<ProjectDto>> ListAsync(bool includeArchived, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Guest);
        var projects = await db.Projects.AsNoTracking()
            .Where(p => includeArchived || p.Status == ProjectStatus.Active)
            .OrderBy(p => p.Name).ToListAsync(ct);
        var counts = await CountsAsync(ct);
        return projects.Select(p => ToDto(p, counts)).ToList();
    }

    public async Task<ProjectDto> GetAsync(Guid id, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Guest);
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Project not found.");
        return ToDto(project, await CountsAsync(ct));
    }

    public async Task<ProjectDto> CreateAsync(string key, string name, string? description, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        key = key.Trim().ToUpperInvariant();
        if (!KeyPattern().IsMatch(key))
        {
            throw ValidationException.For("key", "Use 2 to 6 letters or digits, starting with a letter.");
        }

        name = ValidateName(name);
        await using var exclusive = await db.BeginExclusiveAsync(access.WorkspaceId, ct);
        await entitlements.EnsureCanCreateProjectAsync(access.WorkspaceId, ct);
        if (await db.Projects.AnyAsync(p => p.Key == key, ct))
        {
            throw new ConflictException("project_key_exists", "A project with that key already exists.");
        }

        var project = new Project
        {
            Id = Guid.NewGuid(),
            WorkspaceId = access.WorkspaceId,
            Key = key,
            Name = name,
            Description = Clean(description),
            Status = ProjectStatus.Active,
            CreatedBy = access.UserId,
            CreatedAt = clock.GetUtcNow(),
        };
        db.Projects.Add(project);
        await db.SaveChangesAsync(ct);
        await exclusive.CommitAsync(ct);
        return ToDto(project, new Dictionary<Guid, (int, int)>());
    }

    public async Task<ProjectDto> UpdateAsync(Guid id, string name, string? description, ProjectStatus status, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Project not found.");
        project.Name = ValidateName(name);
        project.Description = Clean(description);
        project.Status = status;
        await db.SaveChangesAsync(ct);
        return ToDto(project, await CountsAsync(ct));
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Project not found.");
        db.Projects.Remove(project); // work items, comments and activity cascade in the database
        await db.SaveChangesAsync(ct);
    }

    private async Task<Dictionary<Guid, (int Open, int Total)>> CountsAsync(CancellationToken ct)
    {
        var rows = await db.WorkItems.AsNoTracking()
            .GroupBy(i => i.ProjectId)
            .Select(g => new { g.Key, Total = g.Count(), Open = g.Count(i => i.Status != WorkItemStatus.Done) })
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.Key, r => (r.Open, r.Total));
    }

    private static ProjectDto ToDto(Project p, Dictionary<Guid, (int Open, int Total)> counts)
    {
        counts.TryGetValue(p.Id, out var c);
        return new ProjectDto(p.Id, p.Key, p.Name, p.Description, p.Status, c.Open, c.Total, p.CreatedAt);
    }

    private static string ValidateName(string name)
    {
        name = name?.Trim() ?? string.Empty;
        return name.Length is < 2 or > 100 ? throw ValidationException.For("name", "Must be between 2 and 100 characters.") : name;
    }

    private static string? Clean(string? value)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return value.Length > 2000 ? throw ValidationException.For("description", "Must be at most 2000 characters.") : value;
    }
}
