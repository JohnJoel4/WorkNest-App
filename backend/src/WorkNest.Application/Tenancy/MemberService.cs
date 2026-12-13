using Microsoft.EntityFrameworkCore;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Billing;
using WorkNest.Application.Common;
using WorkNest.Domain.Tenancy;

namespace WorkNest.Application.Tenancy;

public sealed class MemberService(IAppDbContext db, IUserDirectory users, WorkspaceAccess access, BillingService billing)
{
    public async Task<IReadOnlyList<MemberDto>> ListAsync(CancellationToken ct)
    {
        access.Require(WorkspaceRole.Member);
        var workspaceId = access.WorkspaceId;
        var members = await db.Memberships.AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId)
            .ToListAsync(ct);
        var directory = await users.GetAsync(members.Select(m => m.UserId), ct);
        return members
            .Where(m => directory.ContainsKey(m.UserId))
            .Select(m => new MemberDto(m.UserId, directory[m.UserId].Email, directory[m.UserId].DisplayName, m.Role, m.CreatedAt))
            .OrderByDescending(m => m.Role).ThenBy(m => m.DisplayName)
            .ToList();
    }

    public async Task ChangeRoleAsync(Guid userId, WorkspaceRole newRole, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        var target = await FindAsync(userId, ct);
        if (!WorkspaceRoleRules.CanManage(access.Role, target.Role) || !WorkspaceRoleRules.CanGrant(access.Role, newRole))
        {
            throw new ForbiddenException();
        }

        if (target.Role == WorkspaceRole.Owner && newRole != WorkspaceRole.Owner)
        {
            await EnsureAnotherOwnerAsync(target.UserId, ct);
        }

        target.Role = newRole;
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveAsync(Guid userId, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        var target = await FindAsync(userId, ct);
        if (userId == access.UserId)
        {
            throw new ForbiddenException("Use 'leave workspace' to remove yourself.");
        }

        if (!WorkspaceRoleRules.CanManage(access.Role, target.Role))
        {
            throw new ForbiddenException();
        }

        await RemoveMembershipAsync(target, ct);
    }

    public async Task LeaveAsync(CancellationToken ct)
    {
        var self = await FindAsync(access.UserId, ct);
        if (self.Role == WorkspaceRole.Owner)
        {
            await EnsureAnotherOwnerAsync(self.UserId, ct);
        }

        await RemoveMembershipAsync(self, ct);
    }

    private async Task RemoveMembershipAsync(Membership membership, CancellationToken ct)
    {
        var workspaceId = access.WorkspaceId;
        var userId = membership.UserId;
        await db.TeamMembers.Where(t => t.WorkspaceId == workspaceId && t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.WorkItems.Where(i => i.WorkspaceId == workspaceId && i.AssigneeId == userId).ExecuteUpdateAsync(s => s.SetProperty(i => i.AssigneeId, (Guid?)null), ct);
        db.Memberships.Remove(membership);
        await db.SaveChangesAsync(ct);
        await billing.SyncSeatsAsync(workspaceId, ct);
    }

    private async Task<Membership> FindAsync(Guid userId, CancellationToken ct)
    {
        var workspaceId = access.WorkspaceId;
        return await db.Memberships.FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == userId, ct)
            ?? throw new NotFoundException("Member not found.");
    }

    private async Task EnsureAnotherOwnerAsync(Guid exceptUserId, CancellationToken ct)
    {
        var workspaceId = access.WorkspaceId;
        var others = await db.Memberships.CountAsync(
            m => m.WorkspaceId == workspaceId && m.Role == WorkspaceRole.Owner && m.UserId != exceptUserId, ct);
        if (others == 0)
        {
            throw new ConflictException("last_owner", "A workspace must always have at least one owner. Promote another member first.");
        }
    }
}
