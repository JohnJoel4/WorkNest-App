using Microsoft.EntityFrameworkCore;
using WorkNest.Domain.Billing;
using WorkNest.Domain.Tenancy;
using WorkNest.Domain.Work;

namespace WorkNest.Application.Abstractions;

/// <summary>
/// Persistence abstraction used by application services. The Application layer may use EF Core
/// types (ADR 0009) but never depends on the concrete context, ASP.NET Core or a database provider.
/// </summary>
public interface IAppDbContext
{
    DbSet<Workspace> Workspaces { get; }
    DbSet<Membership> Memberships { get; }
    DbSet<Invitation> Invitations { get; }
    DbSet<Team> Teams { get; }
    DbSet<TeamMember> TeamMembers { get; }
    DbSet<Project> Projects { get; }
    DbSet<WorkItem> WorkItems { get; }
    DbSet<Comment> Comments { get; }
    DbSet<ActivityEntry> Activity { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<Subscription> Subscriptions { get; }
    DbSet<StripeEventRecord> StripeEvents { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Atomically reserves the next item number of a project of the current workspace.</summary>
    /// <summary>
    /// Starts a transaction that holds a per-workspace lock until committed or disposed, so a limit check and the
    /// insert it guards cannot interleave with another request for the same workspace.
    /// </summary>
    Task<IExclusiveScope> BeginExclusiveAsync(Guid workspaceId, CancellationToken cancellationToken = default) => BeginExclusiveAsync(workspaceId.ToString(), cancellationToken);

    /// <summary>Same lock for an arbitrary key, e.g. one webhook event id.</summary>
    Task<IExclusiveScope> BeginExclusiveAsync(string key, CancellationToken cancellationToken = default);

    Task<int> ReserveItemNumberAsync(Guid projectId, CancellationToken cancellationToken = default);
}

public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>The authenticated user's id; throws when called without authentication.</summary>
    Guid UserId { get; }
}

/// <summary>The workspace resolved for the current request, set only after membership is verified.</summary>
public interface ITenantContext
{
    Guid? WorkspaceId { get; }
    WorkspaceRole? Role { get; }
    void Set(Guid workspaceId, WorkspaceRole role);
}

public sealed record UserSummary(Guid Id, string Email, string DisplayName);

public interface IUserDirectory
{
    Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
    Task<UserSummary?> FindByEmailAsync(string email, CancellationToken ct = default);
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

public sealed class AppOptions
{
    public const string Section = "App";

    /// <summary>Public base URL of the web app, used to build links in emails. Configuration only.</summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:3000";

    public int InvitationLifetimeDays { get; set; } = 7;
}

public interface IExclusiveScope : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken = default);
}
