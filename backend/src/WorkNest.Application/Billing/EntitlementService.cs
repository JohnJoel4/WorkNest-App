using Microsoft.EntityFrameworkCore;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Common;
using WorkNest.Domain.Billing;
using WorkNest.Domain.Work;

namespace WorkNest.Application.Billing;

/// <summary>The single place where plan limits are decided. Every limit is enforced here, on the server.</summary>
public sealed class EntitlementService(IAppDbContext db)
{
    public async Task<(Plan Plan, SubscriptionStatus Status, Plan Effective, Subscription? Row)> GetAsync(Guid workspaceId, CancellationToken ct)
    {
        var row = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.WorkspaceId == workspaceId, ct);
        return row is null
            ? (Plan.Free, SubscriptionStatus.None, Plan.Free, null)
            : (row.Plan, row.Status, PlanCatalog.Effective(row.Plan, row.Status), row);
    }

    public async Task<UsageDto> UsageAsync(Guid workspaceId, CancellationToken ct) =>
        new(await SeatsInUseAsync(workspaceId, ct),
            await db.Projects.CountAsync(p => p.WorkspaceId == workspaceId && p.Status == ProjectStatus.Active, ct),
            await db.WorkItems.CountAsync(i => i.WorkspaceId == workspaceId, ct));

    /// <summary>Members plus open invitations, so a workspace cannot invite its way past the seat limit.</summary>
    public async Task<int> SeatsInUseAsync(Guid workspaceId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        return await db.Memberships.CountAsync(m => m.WorkspaceId == workspaceId, ct)
            + await db.Invitations.CountAsync(i => i.WorkspaceId == workspaceId && i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > now, ct);
    }

    /// <param name="alreadyCounted">True when the seat is already held (accepting an invitation that was counted when sent).</param>
    public async Task EnsureCanAddSeatAsync(Guid workspaceId, bool alreadyCounted, CancellationToken ct)
    {
        var limit = LimitsFor((await GetAsync(workspaceId, ct)).Effective).Seats;
        if (limit is null)
        {
            return;
        }

        var used = await SeatsInUseAsync(workspaceId, ct);
        if (alreadyCounted ? used > limit : used >= limit)
        {
            throw Reached($"Your plan allows {limit} members. Upgrade to add more.");
        }
    }

    public async Task EnsureCanCreateProjectAsync(Guid workspaceId, CancellationToken ct)
    {
        var limit = LimitsFor((await GetAsync(workspaceId, ct)).Effective).Projects;
        if (limit is not null && await db.Projects.CountAsync(p => p.WorkspaceId == workspaceId && p.Status == ProjectStatus.Active, ct) >= limit)
        {
            throw Reached($"Your plan allows {limit} active projects. Archive one or upgrade.");
        }
    }

    public async Task EnsureCanCreateItemAsync(Guid workspaceId, CancellationToken ct)
    {
        var limit = LimitsFor((await GetAsync(workspaceId, ct)).Effective).WorkItems;
        if (limit is not null && await db.WorkItems.CountAsync(i => i.WorkspaceId == workspaceId, ct) >= limit)
        {
            throw Reached($"Your plan allows {limit} work items. Upgrade to add more.");
        }
    }

    public static PlanLimits LimitsFor(Plan plan) => PlanCatalog.LimitsFor(plan);

    private static AppException Reached(string message) => new("plan_limit_reached", message, 402);
}
