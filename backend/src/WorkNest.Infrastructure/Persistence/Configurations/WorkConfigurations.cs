using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkNest.Domain.Tenancy;
using WorkNest.Domain.Work;

namespace WorkNest.Infrastructure.Persistence.Configurations;

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> b)
    {
        b.ToTable("projects");
        b.HasKey(p => p.Id);
        b.Property(p => p.Key).HasMaxLength(6).IsRequired();
        b.Property(p => p.Name).HasMaxLength(100).IsRequired();
        b.Property(p => p.Description).HasMaxLength(2000);
        b.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        b.HasAlternateKey(p => new { p.Id, p.WorkspaceId });
        b.HasIndex(p => new { p.WorkspaceId, p.Key }).IsUnique();
        b.HasOne<Workspace>().WithMany().HasForeignKey(p => p.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class WorkItemConfiguration : IEntityTypeConfiguration<WorkItem>
{
    public void Configure(EntityTypeBuilder<WorkItem> b)
    {
        b.ToTable("work_items");
        b.HasKey(i => i.Id);
        b.Property(i => i.Title).HasMaxLength(200).IsRequired();
        b.Property(i => i.Description).HasMaxLength(20000);
        b.Property(i => i.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(i => i.Priority).HasConversion<string>().HasMaxLength(20);
        b.HasAlternateKey(i => new { i.Id, i.WorkspaceId });
        b.HasIndex(i => new { i.ProjectId, i.Number }).IsUnique();
        b.HasIndex(i => new { i.WorkspaceId, i.Status });
        b.HasIndex(i => new { i.WorkspaceId, i.AssigneeId });
        b.HasIndex(i => i.ParentId);
        // Composite foreign keys keep every link inside one workspace.
        b.HasOne<Project>().WithMany().HasForeignKey(i => new { i.ProjectId, i.WorkspaceId })
            .HasPrincipalKey(p => new { p.Id, p.WorkspaceId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<WorkItem>().WithMany().HasForeignKey(i => new { i.ParentId, i.WorkspaceId })
            .HasPrincipalKey(p => new { p.Id, p.WorkspaceId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Membership>().WithMany().HasForeignKey(i => new { i.WorkspaceId, i.AssigneeId })
            .HasPrincipalKey(m => new { m.WorkspaceId, m.UserId }).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class CommentConfiguration : IEntityTypeConfiguration<Comment>
{
    public void Configure(EntityTypeBuilder<Comment> b)
    {
        b.ToTable("comments");
        b.HasKey(c => c.Id);
        b.Property(c => c.Body).HasMaxLength(10000).IsRequired();
        b.HasIndex(c => new { c.WorkItemId, c.CreatedAt });
        b.HasOne<WorkItem>().WithMany().HasForeignKey(c => new { c.WorkItemId, c.WorkspaceId })
            .HasPrincipalKey(i => new { i.Id, i.WorkspaceId }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ActivityEntryConfiguration : IEntityTypeConfiguration<ActivityEntry>
{
    public void Configure(EntityTypeBuilder<ActivityEntry> b)
    {
        b.ToTable("activity");
        b.HasKey(a => a.Id);
        b.Property(a => a.Kind).HasMaxLength(40).IsRequired();
        b.Property(a => a.Detail).HasMaxLength(1000);
        b.HasIndex(a => new { a.WorkItemId, a.CreatedAt });
        b.HasIndex(a => new { a.ProjectId, a.CreatedAt });
        b.HasOne<WorkItem>().WithMany().HasForeignKey(a => new { a.WorkItemId, a.WorkspaceId })
            .HasPrincipalKey(i => new { i.Id, i.WorkspaceId }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.ToTable("notifications");
        b.HasKey(n => n.Id);
        b.Property(n => n.Kind).HasMaxLength(30).IsRequired();
        b.Property(n => n.Message).HasMaxLength(500).IsRequired();
        b.HasIndex(n => new { n.WorkspaceId, n.UserId, n.ReadAt, n.CreatedAt });
        // Notifications disappear with their recipient's membership and with the work item.
        b.HasOne<Membership>().WithMany().HasForeignKey(n => new { n.WorkspaceId, n.UserId })
            .HasPrincipalKey(m => new { m.WorkspaceId, m.UserId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<WorkItem>().WithMany().HasForeignKey(n => new { n.WorkItemId, n.WorkspaceId })
            .HasPrincipalKey(i => new { i.Id, i.WorkspaceId }).OnDelete(DeleteBehavior.Cascade);
    }
}
