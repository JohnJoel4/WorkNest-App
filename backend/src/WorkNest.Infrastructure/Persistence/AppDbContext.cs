using System.Reflection;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using WorkNest.Application.Abstractions;
using WorkNest.Domain;
using WorkNest.Domain.Billing;
using WorkNest.Domain.Tenancy;
using WorkNest.Domain.Work;
using WorkNest.Infrastructure.Email;
using WorkNest.Infrastructure.Identity;

namespace WorkNest.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant)
    : IdentityUserContext<AppUser, Guid>(options), IAppDbContext
{
    public DbSet<Workspace> Workspaces { get; set; } = null!;
    public DbSet<Membership> Memberships { get; set; } = null!;
    public DbSet<Invitation> Invitations { get; set; } = null!;
    public DbSet<Team> Teams { get; set; } = null!;
    public DbSet<TeamMember> TeamMembers { get; set; } = null!;
    public DbSet<Project> Projects { get; set; } = null!;
    public DbSet<WorkItem> WorkItems { get; set; } = null!;
    public DbSet<Comment> Comments { get; set; } = null!;
    public DbSet<ActivityEntry> Activity { get; set; } = null!;
    public DbSet<Notification> Notifications { get; set; } = null!;
    public DbSet<Subscription> Subscriptions { get; set; } = null!;
    public DbSet<StripeEventRecord> StripeEvents { get; set; } = null!;
    public DbSet<DevEmail> DevEmails { get; set; } = null!;

    /// <summary>Evaluated per query by the global filter. Guid.Empty matches nothing, so a missing tenant fails closed.</summary>
    private Guid CurrentWorkspaceId => tenant.WorkspaceId ?? Guid.Empty;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        var modelBuilder = builder;

        var method = typeof(AppDbContext).GetMethod(nameof(ApplyTenantFilter), BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (var entityType in modelBuilder.Model.GetEntityTypes()
                     .Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType)).Select(t => t.ClrType).ToList())
        {
            method.MakeGenericMethod(entityType).Invoke(this, [modelBuilder]);
        }
    }

    private void ApplyTenantFilter<T>(ModelBuilder modelBuilder) where T : class, ITenantOwned =>
        modelBuilder.Entity<T>().HasQueryFilter(e => e.WorkspaceId == CurrentWorkspaceId);

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        GuardTenantWrites();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardTenantWrites();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public async Task<IExclusiveScope> BeginExclusiveAsync(Guid workspaceId, CancellationToken cancellationToken = default)
    {
        if (Database.CurrentTransaction is not null)
        {
            return new ExclusiveScope(null); // already inside a transaction that holds the lock
        }

        var transaction = await Database.BeginTransactionAsync(cancellationToken);
        await Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({workspaceId.ToString()}, 0))", cancellationToken);
        return new ExclusiveScope(transaction);
    }

    private sealed class ExclusiveScope(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction) : IExclusiveScope
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) => transaction?.CommitAsync(cancellationToken) ?? Task.CompletedTask;

        public ValueTask DisposeAsync() => transaction?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    public async Task<int> ReserveItemNumberAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var workspaceId = tenant.WorkspaceId ?? throw new InvalidOperationException("No workspace in context.");
        var connection = Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.Transaction = Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = "UPDATE projects SET next_number = next_number + 1 WHERE id = @id AND workspace_id = @ws RETURNING next_number - 1";
        foreach (var (name, value) in new[] { ("id", projectId), ("ws", workspaceId) })
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is int number ? number : throw new InvalidOperationException("Project not found in this workspace.");
    }

    /// <summary>Prevents writing tenant-owned rows into another workspace than the one in context.</summary>
    private void GuardTenantWrites()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>()
                     .Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            var current = tenant.WorkspaceId;
            if (entry.State == EntityState.Added && entry.Entity.WorkspaceId == Guid.Empty && current is not null)
            {
                entry.Entity.WorkspaceId = current.Value;
            }

            if (current is not null && entry.Entity.WorkspaceId != current.Value)
            {
                throw new InvalidOperationException("Attempted to write a tenant-owned entity outside the current workspace.");
            }
        }
    }
}
