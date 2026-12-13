using Microsoft.EntityFrameworkCore;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Common;
using WorkNest.Domain.Tenancy;

namespace WorkNest.Application.Tenancy;

public sealed class TeamService(IAppDbContext db, WorkspaceAccess access, TimeProvider clock)
{
    public async Task<IReadOnlyList<TeamDto>> ListAsync(CancellationToken ct)
    {
        access.Require(WorkspaceRole.Member);
        var teams = await db.Teams.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);
        var members = await db.TeamMembers.AsNoTracking().ToListAsync(ct);
        return teams.Select(t => ToDto(t, members.Where(m => m.TeamId == t.Id).Select(m => m.UserId).ToList())).ToList();
    }

    public async Task<TeamDto> CreateAsync(string name, string? description, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        name = ValidateName(name);
        if (await db.Teams.AnyAsync(t => t.Name == name, ct))
        {
            throw new ConflictException("team_exists", "A team with that name already exists.");
        }

        var team = new Team
        {
            Id = Guid.NewGuid(),
            WorkspaceId = access.WorkspaceId,
            Name = name,
            Description = Clean(description),
            CreatedAt = clock.GetUtcNow(),
        };
        db.Teams.Add(team);
        await db.SaveChangesAsync(ct);
        return ToDto(team, []);
    }

    public async Task<TeamDto> UpdateAsync(Guid teamId, string name, string? description, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        name = ValidateName(name);
        var team = await db.Teams.FirstOrDefaultAsync(t => t.Id == teamId, ct) ?? throw new NotFoundException();
        if (await db.Teams.AnyAsync(t => t.Name == name && t.Id != teamId, ct))
        {
            throw new ConflictException("team_exists", "A team with that name already exists.");
        }

        team.Name = name;
        team.Description = Clean(description);
        await db.SaveChangesAsync(ct);
        var ids = await db.TeamMembers.Where(m => m.TeamId == teamId).Select(m => m.UserId).ToListAsync(ct);
        return ToDto(team, ids);
    }

    public async Task DeleteAsync(Guid teamId, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        var team = await db.Teams.FirstOrDefaultAsync(t => t.Id == teamId, ct) ?? throw new NotFoundException();
        db.Teams.Remove(team);
        await db.SaveChangesAsync(ct);
    }

    public async Task AddMemberAsync(Guid teamId, Guid userId, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        _ = await db.Teams.FirstOrDefaultAsync(t => t.Id == teamId, ct) ?? throw new NotFoundException();
        var workspaceId = access.WorkspaceId;
        if (!await db.Memberships.AnyAsync(m => m.WorkspaceId == workspaceId && m.UserId == userId, ct))
        {
            throw ValidationException.For("userId", "Only workspace members can join a team.");
        }

        if (await db.TeamMembers.AnyAsync(m => m.TeamId == teamId && m.UserId == userId, ct))
        {
            return;
        }

        db.TeamMembers.Add(new TeamMember { TeamId = teamId, UserId = userId, WorkspaceId = workspaceId, CreatedAt = clock.GetUtcNow() });
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveMemberAsync(Guid teamId, Guid userId, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        _ = await db.Teams.FirstOrDefaultAsync(t => t.Id == teamId, ct) ?? throw new NotFoundException();
        await db.TeamMembers.Where(m => m.TeamId == teamId && m.UserId == userId).ExecuteDeleteAsync(ct);
    }

    private static TeamDto ToDto(Team t, IReadOnlyList<Guid> memberIds) =>
        new(t.Id, t.Name, t.Description, memberIds, t.CreatedAt);

    private static string ValidateName(string? name)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length is < 2 or > 60)
        {
            throw ValidationException.For("name", "Team name must be between 2 and 60 characters.");
        }

        return name;
    }

    private static string? Clean(string? value)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return value.Length > 500 ? throw ValidationException.For("description", "Description is too long (max 500).") : value;
    }
}
