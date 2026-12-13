namespace WorkNest.Domain.Work;

public enum ProjectStatus { Active, Archived }
public enum WorkItemType { Task, Bug, Story }
public enum WorkItemStatus { Todo, InProgress, InReview, Done }
public enum Priority { Low, Medium, High, Urgent }

public class Project : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }

    /// <summary>Short uppercase identifier used in item keys such as WN-12. Unique per workspace.</summary>
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public ProjectStatus Status { get; set; }

    /// <summary>Next item number, advanced atomically by the database so concurrent creates never share a number.</summary>
    public int NextNumber { get; set; } = 1;
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class WorkItem : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid ProjectId { get; set; }
    public int Number { get; set; }
    public WorkItemType Type { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public WorkItemStatus Status { get; set; }
    public Priority Priority { get; set; }
    public Guid? AssigneeId { get; set; }
    public Guid ReporterId { get; set; }

    /// <summary>Set for subtasks. Only one level of nesting is allowed.</summary>
    public Guid? ParentId { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Set when the item enters Done and cleared when it is reopened; feeds completion reporting.</summary>
    public DateTimeOffset? CompletedAt { get; set; }
}

public class Comment : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid WorkItemId { get; set; }
    public Guid AuthorId { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? EditedAt { get; set; }
}

/// <summary>Append-only history of what happened to a work item.</summary>
public class ActivityEntry : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid WorkItemId { get; set; }
    public Guid ActorId { get; set; }

    /// <summary>created, status_changed, assigned, priority_changed, retitled, commented, subtask_added, updated.</summary>
    public string Kind { get; set; } = string.Empty;
    public string? Detail { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>An in-app notification for one workspace member.</summary>
public class Notification : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid UserId { get; set; }
    public Guid? ActorId { get; set; }
    public Guid WorkItemId { get; set; }

    /// <summary>assigned, commented or status_changed.</summary>
    public string Kind { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}
