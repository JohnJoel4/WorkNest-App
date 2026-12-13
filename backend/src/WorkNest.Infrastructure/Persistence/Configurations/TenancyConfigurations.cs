using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkNest.Domain.Tenancy;
using WorkNest.Infrastructure.Email;
using WorkNest.Infrastructure.Identity;

namespace WorkNest.Infrastructure.Persistence.Configurations;

internal sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> b)
    {
        b.Property(u => u.DisplayName).HasMaxLength(100).IsRequired();
        b.Property(u => u.JobTitle).HasMaxLength(100);
    }
}

internal sealed class WorkspaceConfiguration : IEntityTypeConfiguration<Workspace>
{
    public void Configure(EntityTypeBuilder<Workspace> b)
    {
        b.ToTable("workspaces");
        b.HasKey(w => w.Id);
        b.Property(w => w.Name).HasMaxLength(80).IsRequired();
        b.Property(w => w.Slug).HasMaxLength(60).IsRequired();
        b.HasIndex(w => w.Slug).IsUnique();
    }
}

internal sealed class MembershipConfiguration : IEntityTypeConfiguration<Membership>
{
    public void Configure(EntityTypeBuilder<Membership> b)
    {
        b.ToTable("memberships");
        b.HasKey(m => m.Id);
        b.Property(m => m.Role).HasConversion<string>().HasMaxLength(20);
        // Alternate key lets child tables reference (workspace, user) so cross-tenant links are impossible.
        b.HasAlternateKey(m => new { m.WorkspaceId, m.UserId });
        b.HasOne<Workspace>().WithMany().HasForeignKey(m => m.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<AppUser>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(m => m.UserId);
    }
}

internal sealed class InvitationConfiguration : IEntityTypeConfiguration<Invitation>
{
    public void Configure(EntityTypeBuilder<Invitation> b)
    {
        b.ToTable("invitations");
        b.HasKey(i => i.Id);
        b.Property(i => i.Email).HasMaxLength(254).IsRequired();
        b.Property(i => i.Role).HasConversion<string>().HasMaxLength(20);
        b.Property(i => i.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(i => i.TokenHash).IsUnique();
        b.HasIndex(i => new { i.WorkspaceId, i.Email });
        b.HasOne<Workspace>().WithMany().HasForeignKey(i => i.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class TeamConfiguration : IEntityTypeConfiguration<Team>
{
    public void Configure(EntityTypeBuilder<Team> b)
    {
        b.ToTable("teams");
        b.HasKey(t => t.Id);
        b.Property(t => t.Name).HasMaxLength(60).IsRequired();
        b.Property(t => t.Description).HasMaxLength(500);
        b.HasAlternateKey(t => new { t.Id, t.WorkspaceId });
        b.HasIndex(t => new { t.WorkspaceId, t.Name }).IsUnique();
        b.HasOne<Workspace>().WithMany().HasForeignKey(t => t.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class TeamMemberConfiguration : IEntityTypeConfiguration<TeamMember>
{
    public void Configure(EntityTypeBuilder<TeamMember> b)
    {
        b.ToTable("team_members");
        b.HasKey(m => new { m.TeamId, m.UserId });
        b.HasOne<Team>().WithMany().HasForeignKey(m => new { m.TeamId, m.WorkspaceId })
            .HasPrincipalKey(t => new { t.Id, t.WorkspaceId }).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Membership>().WithMany().HasForeignKey(m => new { m.WorkspaceId, m.UserId })
            .HasPrincipalKey(m => new { m.WorkspaceId, m.UserId }).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(m => m.UserId);
    }
}

internal sealed class DevEmailConfiguration : IEntityTypeConfiguration<DevEmail>
{
    public void Configure(EntityTypeBuilder<DevEmail> b)
    {
        b.ToTable("dev_emails");
        b.HasKey(e => e.Id);
        b.Property(e => e.To).HasMaxLength(254).IsRequired();
        b.Property(e => e.Subject).HasMaxLength(200).IsRequired();
        b.HasIndex(e => new { e.To, e.CreatedAt });
    }
}
