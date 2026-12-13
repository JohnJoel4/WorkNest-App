using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkNest.Domain.Billing;
using WorkNest.Domain.Tenancy;

namespace WorkNest.Infrastructure.Persistence.Configurations;

internal sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> b)
    {
        b.ToTable("subscriptions");
        b.HasKey(s => s.Id);
        b.Property(s => s.Plan).HasConversion<string>().HasMaxLength(20);
        b.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(s => s.StripeCustomerId).HasMaxLength(100);
        b.Property(s => s.StripeSubscriptionId).HasMaxLength(100);
        b.HasIndex(s => s.WorkspaceId).IsUnique();
        b.HasIndex(s => s.StripeCustomerId);
        b.HasIndex(s => s.StripeSubscriptionId);
        b.HasOne<Workspace>().WithMany().HasForeignKey(s => s.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class StripeEventConfiguration : IEntityTypeConfiguration<StripeEventRecord>
{
    public void Configure(EntityTypeBuilder<StripeEventRecord> b)
    {
        b.ToTable("stripe_events");
        b.HasKey(e => e.Id);
        b.Property(e => e.Id).HasMaxLength(100);
        b.Property(e => e.Type).HasMaxLength(100).IsRequired();
        b.Property(e => e.Outcome).HasMaxLength(40);
    }
}
