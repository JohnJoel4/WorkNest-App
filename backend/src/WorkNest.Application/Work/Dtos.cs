using WorkNest.Domain.Work;

namespace WorkNest.Application.Work;

public sealed record ProjectDto(
    Guid Id, string Key, string Name, string? Description, ProjectStatus Status,
    int OpenItems, int TotalItems, DateTimeOffset CreatedAt);

public sealed record WorkItemDto(
    Guid Id, Guid ProjectId, string ProjectKey, int Number, string Key, WorkItemType Type, string Title,
    WorkItemStatus Status, Priority Priority, Guid? AssigneeId, string? AssigneeName, Guid ReporterId,
    Guid? ParentId, DateOnly? DueDate, int SubtaskCount, int SubtasksDone, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record WorkItemDetailDto(WorkItemDto Item, string? Description, string? ReporterName, WorkItemDto? Parent, IReadOnlyList<WorkItemDto> Subtasks);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public sealed record CommentDto(Guid Id, Guid WorkItemId, Guid AuthorId, string AuthorName, string Body, DateTimeOffset CreatedAt, DateTimeOffset? EditedAt);

public sealed record ActivityDto(Guid Id, Guid WorkItemId, string ItemKey, Guid ActorId, string ActorName, string Kind, string? Detail, DateTimeOffset CreatedAt);

public sealed record CreateItemInput(
    WorkItemType Type, string Title, string? Description, Priority Priority, Guid? AssigneeId, DateOnly? DueDate, Guid? ParentId);

/// <summary>Partial update: null means unchanged; use the Clear flags to remove an assignee or due date.</summary>
public sealed record UpdateItemInput(
    string? Title, string? Description, WorkItemType? Type, WorkItemStatus? Status, Priority? Priority,
    Guid? AssigneeId, bool ClearAssignee, DateOnly? DueDate, bool ClearDueDate);

public sealed record ItemQuery
{
    public Guid? ProjectId { get; init; }
    public IReadOnlyList<WorkItemStatus>? Statuses { get; init; }
    public WorkItemType? Type { get; init; }
    public Priority? Priority { get; init; }
    public Guid? AssigneeId { get; init; }
    public bool Unassigned { get; init; }
    public bool AssignedToMe { get; init; }
    public bool IncludeSubtasks { get; init; }
    public string? Text { get; init; }
    public string Sort { get; init; } = "created";
    public bool Descending { get; init; } = true;
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}
