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
