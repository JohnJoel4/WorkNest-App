using WorkNest.Domain.Tenancy;

namespace WorkNest.Api.Contracts;

public sealed record RegisterRequest(string? Email, string? Password, string? DisplayName);
public sealed record LoginRequest(string? Email, string? Password);
public sealed record EmailRequest(string? Email);
public sealed record ConfirmEmailRequest(Guid UserId, string? Token);
public sealed record ResetPasswordRequest(string? Email, string? Token, string? NewPassword);
public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);
public sealed record UpdateProfileRequest(string? DisplayName, string? JobTitle);
public sealed record UserDto(Guid Id, string Email, string DisplayName, string? JobTitle);

public sealed record NameRequest(string? Name);
public sealed record TeamRequest(string? Name, string? Description);
public sealed record InviteRequest(string? Email, WorkspaceRole Role);
public sealed record ChangeRoleRequest(WorkspaceRole Role);
public sealed record TokenRequest(string? Token);

public sealed record CreateProjectRequest(string? Key, string? Name, string? Description);
public sealed record UpdateProjectRequest(string? Name, string? Description, WorkNest.Domain.Work.ProjectStatus Status);
public sealed record CreateItemRequest(
    WorkNest.Domain.Work.WorkItemType Type, string? Title, string? Description, WorkNest.Domain.Work.Priority Priority,
    Guid? AssigneeId, DateOnly? DueDate, Guid? ParentId);
public sealed record UpdateItemRequest(
    string? Title, string? Description, WorkNest.Domain.Work.WorkItemType? Type, WorkNest.Domain.Work.WorkItemStatus? Status,
    WorkNest.Domain.Work.Priority? Priority, Guid? AssigneeId, bool ClearAssignee, DateOnly? DueDate, bool ClearDueDate);
public sealed record CommentRequest(string? Body);
public sealed record CheckoutPlanRequest(WorkNest.Domain.Billing.Plan Plan);
public sealed record SimulateRequest(WorkNest.Domain.Billing.Plan Plan, WorkNest.Domain.Billing.SubscriptionStatus Status);
