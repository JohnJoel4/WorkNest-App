using WorkNest.Application.Abstractions;
using WorkNest.Domain.Tenancy;

namespace WorkNest.Infrastructure.Tenancy;

/// <summary>Scoped holder for the workspace resolved (and membership-verified) for the current request.</summary>
public sealed class TenantContext : ITenantContext
{
    public Guid? WorkspaceId { get; private set; }
    public WorkspaceRole? Role { get; private set; }

    public void Set(Guid workspaceId, WorkspaceRole role)
    {
        WorkspaceId = workspaceId;
        Role = role;
    }
}
