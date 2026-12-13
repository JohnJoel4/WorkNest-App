namespace WorkNest.Domain.Tenancy;

/// <summary>Workspace roles ordered by privilege (higher value = more privilege).</summary>
public enum WorkspaceRole
{
    Guest = 0,
    Member = 1,
    Admin = 2,
    Owner = 3,
}

public static class WorkspaceRoleRules
{
    public static bool AtLeast(this WorkspaceRole role, WorkspaceRole minimum) => role >= minimum;

    /// <summary>Owners manage everyone; admins manage members and guests but never owners or other admins.</summary>
    public static bool CanManage(WorkspaceRole actor, WorkspaceRole target) => actor switch
    {
        WorkspaceRole.Owner => true,
        WorkspaceRole.Admin => target < WorkspaceRole.Admin,
        _ => false,
    };

    /// <summary>Roles an actor may grant. Admins can grant Member or Guest only.</summary>
    public static bool CanGrant(WorkspaceRole actor, WorkspaceRole granted) => actor switch
    {
        WorkspaceRole.Owner => true,
        WorkspaceRole.Admin => granted < WorkspaceRole.Admin,
        _ => false,
    };
}
