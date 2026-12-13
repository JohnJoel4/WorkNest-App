using WorkNest.Application.Abstractions;
using WorkNest.Application.Common;
using WorkNest.Domain.Tenancy;

namespace WorkNest.Application.Tenancy;

/// <summary>Central place for tenant and role checks so every service enforces them the same way.</summary>
public sealed class WorkspaceAccess(ITenantContext tenant, ICurrentUser user)
{
    public Guid WorkspaceId => tenant.WorkspaceId ?? throw new InvalidOperationException("No workspace in context.");
    public WorkspaceRole Role => tenant.Role ?? throw new InvalidOperationException("No workspace in context.");
    public Guid UserId => user.UserId;

    public void Require(WorkspaceRole minimum)
    {
        if (!Role.AtLeast(minimum))
        {
            throw new ForbiddenException();
        }
    }
}
