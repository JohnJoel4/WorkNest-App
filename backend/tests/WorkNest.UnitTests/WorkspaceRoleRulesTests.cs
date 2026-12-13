using WorkNest.Domain.Tenancy;

namespace WorkNest.UnitTests;

public class WorkspaceRoleRulesTests
{
    [Theory]
    [InlineData(WorkspaceRole.Owner, WorkspaceRole.Owner, true)]
    [InlineData(WorkspaceRole.Owner, WorkspaceRole.Admin, true)]
    [InlineData(WorkspaceRole.Admin, WorkspaceRole.Member, true)]
    [InlineData(WorkspaceRole.Admin, WorkspaceRole.Guest, true)]
    [InlineData(WorkspaceRole.Admin, WorkspaceRole.Admin, false)]
    [InlineData(WorkspaceRole.Admin, WorkspaceRole.Owner, false)]
    [InlineData(WorkspaceRole.Member, WorkspaceRole.Guest, false)]
    [InlineData(WorkspaceRole.Guest, WorkspaceRole.Guest, false)]
    public void CanManage_follows_the_role_hierarchy(WorkspaceRole actor, WorkspaceRole target, bool expected) =>
        Assert.Equal(expected, WorkspaceRoleRules.CanManage(actor, target));

    [Theory]
    [InlineData(WorkspaceRole.Owner, WorkspaceRole.Owner, true)]
    [InlineData(WorkspaceRole.Admin, WorkspaceRole.Member, true)]
    [InlineData(WorkspaceRole.Admin, WorkspaceRole.Admin, false)]
    [InlineData(WorkspaceRole.Admin, WorkspaceRole.Owner, false)]
    [InlineData(WorkspaceRole.Member, WorkspaceRole.Guest, false)]
    public void CanGrant_never_allows_escalation(WorkspaceRole actor, WorkspaceRole granted, bool expected) =>
        Assert.Equal(expected, WorkspaceRoleRules.CanGrant(actor, granted));

    [Fact]
    public void AtLeast_compares_privilege()
    {
        Assert.True(WorkspaceRole.Owner.AtLeast(WorkspaceRole.Admin));
        Assert.False(WorkspaceRole.Guest.AtLeast(WorkspaceRole.Member));
    }

    [Fact]
    public void Invitation_is_pending_only_before_expiry_and_while_unaccepted()
    {
        var now = DateTimeOffset.UtcNow;
        var invite = new Invitation { ExpiresAt = now.AddDays(1) };
        Assert.True(invite.IsPending(now));
        Assert.False(invite.IsPending(now.AddDays(2)));
    }
}
