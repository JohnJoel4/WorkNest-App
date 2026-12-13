using System.Reflection;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using WorkNest.Application.Abstractions;
using WorkNest.Domain;
using WorkNest.Domain.Tenancy;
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
