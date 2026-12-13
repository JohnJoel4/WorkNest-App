namespace WorkNest.Domain;

/// <summary>Implemented by every entity that belongs to exactly one workspace (tenant).</summary>
public interface ITenantOwned
{
    Guid WorkspaceId { get; set; }
}
