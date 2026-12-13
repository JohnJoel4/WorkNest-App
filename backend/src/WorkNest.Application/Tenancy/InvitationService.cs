using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Billing;
using WorkNest.Application.Common;
using WorkNest.Domain.Tenancy;

namespace WorkNest.Application.Tenancy;

public sealed class InvitationService(
    IAppDbContext db, IUserDirectory users, IEmailSender email, ICurrentUser currentUser,
    WorkspaceAccess access, TimeProvider clock, IOptions<AppOptions> options,
    EntitlementService entitlements, BillingService billing)
{
    public async Task<IReadOnlyList<InvitationDto>> ListPendingAsync(CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        var workspaceId = access.WorkspaceId;
        var now = clock.GetUtcNow();
        return await db.Invitations.AsNoTracking()
            .Where(i => i.WorkspaceId == workspaceId && i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > now)
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => new InvitationDto(i.Id, i.Email, i.Role, i.CreatedAt, i.ExpiresAt))
            .ToListAsync(ct);
    }

    public async Task<InvitationDto> CreateAsync(string emailAddress, WorkspaceRole role, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        if (!WorkspaceRoleRules.CanGrant(access.Role, role))
        {
            throw new ForbiddenException();
        }

        var normalized = NormalizeEmail(emailAddress);
        var workspaceId = access.WorkspaceId;
        var existing = await users.FindByEmailAsync(normalized, ct);
        if (existing is not null &&
            await db.Memberships.AnyAsync(m => m.WorkspaceId == workspaceId && m.UserId == existing.Id, ct))
        {
            throw new ConflictException("already_member", "That person is already a member of this workspace.");
        }

        await using var exclusive = await db.BeginExclusiveAsync(workspaceId, ct);
        var now = clock.GetUtcNow();
        var open = await db.Invitations
            .Where(i => i.WorkspaceId == workspaceId && i.Email == normalized && i.AcceptedAt == null && i.RevokedAt == null)
            .ToListAsync(ct);
        if (!open.Any(i => i.ExpiresAt > now))
        {
            await entitlements.EnsureCanAddSeatAsync(workspaceId, alreadyCounted: false, ct); // a re-invite replaces a seat already held
        }

        foreach (var old in open)
        {
            old.RevokedAt = now;
        }

        var token = System.Buffers.Text.Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            Email = normalized,
            Role = role,
            TokenHash = Hash(token),
            InvitedByUserId = currentUser.UserId,
            CreatedAt = now,
            ExpiresAt = now.AddDays(options.Value.InvitationLifetimeDays),
        };
        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(ct);
        await exclusive.CommitAsync(ct);

        var workspace = await db.Workspaces.AsNoTracking().FirstAsync(w => w.Id == workspaceId, ct);
        var link = $"{options.Value.PublicBaseUrl.TrimEnd('/')}/invitations/accept?token={token}";
        await email.SendAsync(normalized, $"You're invited to {workspace.Name} on WorkNest",
            $"You have been invited to join \"{workspace.Name}\" as {role}.\n\nAccept the invitation: {link}\n\nThe link expires on {invitation.ExpiresAt:yyyy-MM-dd}.", ct);

        return new InvitationDto(invitation.Id, invitation.Email, invitation.Role, invitation.CreatedAt, invitation.ExpiresAt);
    }

    public async Task RevokeAsync(Guid invitationId, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        var workspaceId = access.WorkspaceId;
        var invitation = await db.Invitations.FirstOrDefaultAsync(i => i.Id == invitationId && i.WorkspaceId == workspaceId, ct)
            ?? throw new NotFoundException();
        invitation.RevokedAt ??= clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
    }

    public async Task<InvitationPreviewDto> PreviewAsync(string token, CancellationToken ct)
    {
        var invitation = await FindPendingAsync(token, ct);
        var workspace = await db.Workspaces.AsNoTracking().FirstAsync(w => w.Id == invitation.WorkspaceId, ct);
        return new InvitationPreviewDto(workspace.Name, invitation.Email, invitation.Role);
    }

    public async Task<WorkspaceDto> AcceptAsync(string token, CancellationToken ct)
    {
        var invitation = await FindPendingAsync(token, ct);
        var me = (await users.GetAsync([currentUser.UserId], ct)).Values.FirstOrDefault()
            ?? throw new ForbiddenException();
        if (!string.Equals(me.Email, invitation.Email, StringComparison.OrdinalIgnoreCase))
        {
            throw new ForbiddenException("This invitation was sent to a different email address.", "invitation_email_mismatch");
        }

        await using var exclusive = await db.BeginExclusiveAsync(invitation.WorkspaceId, ct);
        var now = clock.GetUtcNow();
        var already = await db.Memberships.AnyAsync(
            m => m.WorkspaceId == invitation.WorkspaceId && m.UserId == me.Id, ct);
        if (!already)
        {
            await entitlements.EnsureCanAddSeatAsync(invitation.WorkspaceId, alreadyCounted: true, ct);
            db.Memberships.Add(new Membership
            {
                Id = Guid.NewGuid(),
                WorkspaceId = invitation.WorkspaceId,
                UserId = me.Id,
                Role = invitation.Role,
                CreatedAt = now,
            });
        }

        invitation.AcceptedAt = now;
        await db.SaveChangesAsync(ct);
        await exclusive.CommitAsync(ct);
        await billing.SyncSeatsAsync(invitation.WorkspaceId, ct);

        var w = await db.Workspaces.AsNoTracking().FirstAsync(x => x.Id == invitation.WorkspaceId, ct);
        var role = await db.Memberships.Where(m => m.WorkspaceId == w.Id && m.UserId == me.Id).Select(m => m.Role).FirstAsync(ct);
        return new WorkspaceDto(w.Id, w.Name, w.Slug, role, w.CreatedAt);
    }

    private async Task<Invitation> FindPendingAsync(string token, CancellationToken ct)
    {
        var hash = Hash(token ?? string.Empty);
        var invitation = await db.Invitations.FirstOrDefaultAsync(i => i.TokenHash == hash, ct);
        if (invitation is null || !invitation.IsPending(clock.GetUtcNow()))
        {
            throw new NotFoundException("This invitation is invalid or has expired.");
        }

        return invitation;
    }

    private static string NormalizeEmail(string? value)
    {
        value = value?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!MailAddress.TryCreate(value, out var parsed) || parsed.Address != value || value.Length > 254)
        {
            throw ValidationException.For("email", "Enter a valid email address.");
        }

        return value;
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
