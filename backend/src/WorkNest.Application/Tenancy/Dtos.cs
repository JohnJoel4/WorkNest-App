using WorkNest.Domain.Tenancy;

namespace WorkNest.Application.Tenancy;

public sealed record WorkspaceDto(Guid Id, string Name, string Slug, WorkspaceRole Role, DateTimeOffset CreatedAt);

public sealed record MemberDto(Guid UserId, string Email, string DisplayName, WorkspaceRole Role, DateTimeOffset JoinedAt);

public sealed record InvitationDto(Guid Id, string Email, WorkspaceRole Role, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

public sealed record InvitationPreviewDto(string WorkspaceName, string Email, WorkspaceRole Role);

public sealed record TeamDto(Guid Id, string Name, string? Description, IReadOnlyList<Guid> MemberIds, DateTimeOffset CreatedAt);
