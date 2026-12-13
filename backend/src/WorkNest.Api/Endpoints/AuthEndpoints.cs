using Microsoft.AspNetCore.Authentication;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using WorkNest.Api.Contracts;
using WorkNest.Api.Http;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Common;
using WorkNest.Infrastructure.Identity;

namespace WorkNest.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auth");

        g.MapGet("/csrf", (HttpContext http, IAntiforgery af) =>
        {
            var tokens = af.GetAndStoreTokens(http);
            return Results.Ok(new { token = tokens.RequestToken });
        });

        var anon = g.MapGroup("").RequireRateLimiting("auth");

        anon.MapPost("/register", async (RegisterRequest r, UserManager<AppUser> users, IEmailSender email,
            IOptions<AppOptions> opts, TimeProvider clock, EmailThrottle throttle, CancellationToken ct) =>
        {
            var address = Rules.Email(r.Email);
            var name = Rules.Text(r.DisplayName, "displayName", 1, 100);
            var password = Rules.Required(r.Password, "password", 128);
            var user = new AppUser { Id = Guid.NewGuid(), UserName = address, Email = address, DisplayName = name, CreatedAt = clock.GetUtcNow() };
            var result = await users.CreateAsync(user, password);
            if (result.Succeeded)
            {
                if (throttle.TryAcquire("confirm", address))
                {
                    await SendConfirmationAsync(users, email, opts.Value, user, ct);
                }
            }
            else if (result.Errors.Any(e => e.Code is "DuplicateUserName" or "DuplicateEmail"))
            {
                // Do not reveal that the account exists; behave exactly like a fresh registration.
            }
            else
            {
                throw new ValidationException(result.Errors.GroupBy(e => e.Code.StartsWith("Password", StringComparison.Ordinal) ? "password" : "email")
                    .ToDictionary(x => x.Key, x => x.Select(e => e.Description).ToArray()));
            }

            return Results.Accepted();
        });

        anon.MapPost("/resend-confirmation", async (EmailRequest r, UserManager<AppUser> users, IEmailSender email,
            IOptions<AppOptions> opts, EmailThrottle throttle, CancellationToken ct) =>
        {
            var address = Rules.Email(r.Email);
            var user = await users.FindByEmailAsync(address);
            if (user is not null && !await users.IsEmailConfirmedAsync(user) && throttle.TryAcquire("confirm", address))
            {
                await SendConfirmationAsync(users, email, opts.Value, user, ct);
            }

            return Results.Accepted();
        });

        anon.MapPost("/confirm-email", async (ConfirmEmailRequest r, UserManager<AppUser> users) =>
        {
            var user = await users.FindByIdAsync(r.UserId.ToString());
            var ok = user is not null && (await users.ConfirmEmailAsync(user, Rules.Required(r.Token, "token"))).Succeeded;
            return ok ? Results.NoContent() : throw new AppException("invalid_token", "The confirmation link is invalid or has expired.", 400);
        });

        anon.MapPost("/login", async (LoginRequest r, UserManager<AppUser> users, SignInManager<AppUser> signIn, SessionTracker sessions, CancellationToken ct) =>
        {
            var user = await users.FindByEmailAsync(Rules.Email(r.Email));
            var password = Rules.Required(r.Password, "password", 128);
            if (user is null)
            {
                // Equalize timing a little and avoid revealing which part was wrong.
                users.PasswordHasher.HashPassword(new AppUser(), password);
                return Results.Problem(statusCode: 401, title: "Invalid email or password.", extensions: new Dictionary<string, object?> { ["code"] = "invalid_credentials" });
            }

            var check = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
            if (!check.Succeeded && !check.IsNotAllowed)
            {
                return Results.Problem(statusCode: 401, title: "Invalid email or password.", extensions: new Dictionary<string, object?> { ["code"] = "invalid_credentials" });
            }

            if (!await users.IsEmailConfirmedAsync(user))
            {
                return Results.Problem(statusCode: 403, title: "Confirm your email address before signing in.", extensions: new Dictionary<string, object?> { ["code"] = "email_not_confirmed" });
            }

            await signIn.SignInWithClaimsAsync(user, new AuthenticationProperties { IsPersistent = false }, [await sessions.StartAsync(user.Id, ct)]);
            return Results.Ok(ToDto(user));
        });

        anon.MapPost("/forgot-password", async (EmailRequest r, UserManager<AppUser> users, IEmailSender email,
            IOptions<AppOptions> opts, EmailThrottle throttle, CancellationToken ct) =>
        {
            var address = Rules.Email(r.Email);
            var user = await users.FindByEmailAsync(address);
            if (user is not null && await users.IsEmailConfirmedAsync(user) && throttle.TryAcquire("reset", address))
            {
                var token = await users.GeneratePasswordResetTokenAsync(user);
                var link = $"{opts.Value.PublicBaseUrl}/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={Uri.EscapeDataString(token)}";
                await email.SendAsync(user.Email!, "Reset your WorkNest password", $"Use this link within 2 hours to choose a new password: {link}", ct);
            }

            return Results.Accepted();
        });

        anon.MapPost("/reset-password", async (ResetPasswordRequest r, UserManager<AppUser> users, SessionTracker sessions, CancellationToken ct) =>
        {
            var user = await users.FindByEmailAsync(Rules.Email(r.Email));
            var password = Rules.Required(r.NewPassword, "newPassword", 128);
            var token = Rules.Required(r.Token, "token");
            if (user is null)
            {
                throw new AppException("invalid_token", "The reset link is invalid or has expired.", 400);
            }

            var result = await users.ResetPasswordAsync(user, token, password);
            if (!result.Succeeded)
            {
                if (result.Errors.Any(e => e.Code.StartsWith("Password", StringComparison.Ordinal)))
                {
                    throw ValidationException.For("newPassword", string.Join(" ", result.Errors.Select(e => e.Description)));
                }

                throw new AppException("invalid_token", "The reset link is invalid or has expired.", 400);
            }

            await users.ResetAccessFailedCountAsync(user);
            await sessions.EndAllAsync(user.Id, ct);
            return Results.NoContent();
        });

        var authed = g.MapGroup("").RequireAuthorization();

        authed.MapPost("/logout", async (HttpContext http, ICurrentUser me, SignInManager<AppUser> signIn, SessionTracker sessions, CancellationToken ct) =>
        {
            await sessions.EndAsync(me.UserId, SessionTracker.SidOf(http.User), ct);
            await signIn.SignOutAsync();
            return Results.NoContent();
        });

        authed.MapGet("/me", async (ICurrentUser me, UserManager<AppUser> users) =>
            Results.Ok(ToDto(await users.FindByIdAsync(me.UserId.ToString()) ?? throw new NotFoundException("User not found."))));

        authed.MapPatch("/me", async (UpdateProfileRequest r, ICurrentUser me, UserManager<AppUser> users) =>
        {
            var user = await users.FindByIdAsync(me.UserId.ToString()) ?? throw new NotFoundException("User not found.");
            user.DisplayName = Rules.Text(r.DisplayName, "displayName", 1, 100);
            var title = r.JobTitle?.Trim();
            user.JobTitle = string.IsNullOrEmpty(title) ? null : Rules.Text(title, "jobTitle", 1, 100);
            await users.UpdateAsync(user);
            return Results.Ok(ToDto(user));
        });

        authed.MapPost("/change-password", async (HttpContext http, ChangePasswordRequest r, ICurrentUser me, UserManager<AppUser> users, SignInManager<AppUser> signIn, SessionTracker sessions, CancellationToken ct) =>
        {
            var user = await users.FindByIdAsync(me.UserId.ToString()) ?? throw new NotFoundException("User not found.");
            var result = await users.ChangePasswordAsync(user, Rules.Required(r.CurrentPassword, "currentPassword", 128), Rules.Required(r.NewPassword, "newPassword", 128));
            if (!result.Succeeded)
            {
                var field = result.Errors.Any(e => e.Code == "PasswordMismatch") ? "currentPassword" : "newPassword";
                throw ValidationException.For(field, string.Join(" ", result.Errors.Select(e => e.Description)));
            }

            // Keep this browser signed in under a fresh session id; every other session ends (new security stamp, old ids removed).
            await sessions.EndAllAsync(user.Id, ct);
            await signIn.SignInWithClaimsAsync(user, new AuthenticationProperties { IsPersistent = false }, [await sessions.StartAsync(user.Id, ct)]);
            return Results.NoContent();
        });

        authed.MapPost("/sign-out-everywhere", async (ICurrentUser me, UserManager<AppUser> users, SignInManager<AppUser> signIn, SessionTracker sessions, CancellationToken ct) =>
        {
            var user = await users.FindByIdAsync(me.UserId.ToString()) ?? throw new NotFoundException("User not found.");
            await users.UpdateSecurityStampAsync(user);
            await sessions.EndAllAsync(user.Id, ct);
            await signIn.SignOutAsync();
            return Results.NoContent();
        });
    }

    private static UserDto ToDto(AppUser u) => new(u.Id, u.Email!, u.DisplayName, u.JobTitle);

    private static async Task SendConfirmationAsync(UserManager<AppUser> users, IEmailSender email, AppOptions opts, AppUser user, CancellationToken ct)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var link = $"{opts.PublicBaseUrl}/confirm-email?userId={user.Id}&token={Uri.EscapeDataString(token)}";
        await email.SendAsync(user.Email!, "Confirm your WorkNest email", $"Welcome to WorkNest. Confirm your email within 2 hours: {link}", ct);
    }
}
