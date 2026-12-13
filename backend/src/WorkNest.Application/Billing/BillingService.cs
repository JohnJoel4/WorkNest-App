using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Common;
using WorkNest.Application.Tenancy;
using WorkNest.Domain.Billing;
using WorkNest.Domain.Tenancy;

namespace WorkNest.Application.Billing;

public sealed class BillingService(
    IAppDbContext db, EntitlementService entitlements, IBillingGateway gateway, WorkspaceAccess access,
    IUserDirectory users, IOptions<BillingOptions> billing, IOptions<AppOptions> app, StripeWebhookService webhooks,
    TimeProvider clock, ILogger<BillingService> logger)
{
    public async Task<BillingStatusDto> GetStatusAsync(CancellationToken ct)
    {
        access.Require(WorkspaceRole.Admin);
        var workspaceId = access.WorkspaceId;
        var (plan, status, effective, row) = await entitlements.GetAsync(workspaceId, ct);
        return new BillingStatusDto(
            plan, effective, status, row?.CancelAtPeriodEnd ?? false, row?.CurrentPeriodEnd,
            await entitlements.UsageAsync(workspaceId, ct), Info(effective),
            Enum.GetValues<Plan>().Select(Info).ToList(), gateway.IsConfigured, row?.StripeCustomerId is not null);
    }

    public async Task<string> StartCheckoutAsync(Plan plan, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Owner);
        if (plan == Plan.Free)
        {
            throw ValidationException.For("plan", "Choose a paid plan.");
        }

        if (!gateway.IsConfigured || billing.Value.PriceIdFor(plan) is null)
        {
            throw new AppException("billing_not_configured", "Billing is not configured for this environment.", 503);
        }

        var workspaceId = access.WorkspaceId;
        var (_, status, effective, row) = await entitlements.GetAsync(workspaceId, ct);
        if (effective != Plan.Free && status != SubscriptionStatus.Canceled)
        {
            throw new ConflictException("already_subscribed", "This workspace already has a subscription. Use the billing portal to change it.");
        }

        var email = (await users.GetAsync([access.UserId], ct)).Values.First().Email;
        var seats = Math.Max(1, await db.Memberships.CountAsync(m => m.WorkspaceId == workspaceId, ct));
        var baseUrl = $"{app.Value.PublicBaseUrl.TrimEnd('/')}/w/{workspaceId}/billing";
        return await gateway.CreateCheckoutSessionAsync(
            new CheckoutRequest(workspaceId, plan, seats, row?.StripeCustomerId, email, $"{baseUrl}?checkout=success", $"{baseUrl}?checkout=cancelled"), ct);
    }

    public async Task<string> OpenPortalAsync(CancellationToken ct)
    {
        access.Require(WorkspaceRole.Owner);
        var customer = (await entitlements.GetAsync(access.WorkspaceId, ct)).Row?.StripeCustomerId
            ?? throw new ConflictException("no_customer", "This workspace has no billing account yet.");
        if (!gateway.IsConfigured)
        {
            throw new AppException("billing_not_configured", "Billing is not configured for this environment.", 503);
        }

        return await gateway.CreatePortalSessionAsync(customer, $"{app.Value.PublicBaseUrl.TrimEnd('/')}/w/{access.WorkspaceId}/billing", ct);
    }

    /// <summary>
    /// Development only: drives the real webhook pipeline with synthetic subscription events so the full
    /// upgrade/downgrade flow can be exercised without reaching Stripe. Disabled unless explicitly enabled.
    /// </summary>
    public async Task<string> SimulateAsync(Plan plan, SubscriptionStatus status, CancellationToken ct)
    {
        access.Require(WorkspaceRole.Owner);
        if (!billing.Value.EnableSimulator)
        {
            throw new NotFoundException();
        }

        var workspaceId = access.WorkspaceId;
        var row = (await entitlements.GetAsync(workspaceId, ct)).Row;
        var customer = row?.StripeCustomerId ?? $"cus_sim_{workspaceId:N}";
        var subscription = row?.StripeSubscriptionId ?? $"sub_sim_{workspaceId:N}";
        var seats = Math.Max(1, await db.Memberships.CountAsync(m => m.WorkspaceId == workspaceId, ct));
        var price = billing.Value.PriceIdFor(plan == Plan.Free ? Plan.Pro : plan) ?? "price_sim";
        var created = Math.Max(clock.GetUtcNow().ToUnixTimeSeconds(), (row?.LastEventCreated ?? 0) + 1);
        var type = status == SubscriptionStatus.Canceled ? "customer.subscription.deleted" : "customer.subscription.updated";
        var payload = System.Text.Json.JsonSerializer.Serialize(new
        {
            id = $"evt_sim_{Guid.NewGuid():N}",
            type,
            created,
            data = new
            {
                @object = new
                {
                    id = subscription,
                    customer,
                    status = status.ToString().ToLowerInvariant() switch { "pastdue" => "past_due", var other => other },
                    cancel_at_period_end = false,
                    current_period_end = clock.GetUtcNow().AddDays(30).ToUnixTimeSeconds(),
                    metadata = new { workspace_id = workspaceId },
                    items = new { data = new[] { new { quantity = seats, price = new { id = price } } } },
                },
            },
        });
        return await webhooks.ProcessAsync(payload, ct);
    }

    /// <summary>Keeps the billed seat quantity equal to the member count. Failures are logged, never surfaced to the member change.</summary>
    public async Task SyncSeatsAsync(Guid workspaceId, CancellationToken ct)
    {
        try
        {
            var row = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.WorkspaceId == workspaceId, ct);
            if (row?.StripeSubscriptionId is null || row.Status is not (SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue) || !gateway.IsConfigured)
            {
                return;
            }

            var seats = Math.Max(1, await db.Memberships.CountAsync(m => m.WorkspaceId == workspaceId, ct));
            if (seats != row.Seats)
            {
                await gateway.UpdateSeatsAsync(row.StripeSubscriptionId, seats, ct);
            }
        }
#pragma warning disable CA1031 // a billing sync problem must never block adding or removing a member
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogWarning(ex, "Seat sync failed for workspace {WorkspaceId}", workspaceId);
        }
    }

    private PlanInfo Info(Plan plan)
    {
        var limits = PlanCatalog.LimitsFor(plan);
        billing.Value.UnitAmountCents.TryGetValue(plan.ToString(), out var cents);
        return new PlanInfo(plan, limits.Seats, limits.Projects, limits.WorkItems, plan == Plan.Free ? 0 : cents, billing.Value.Currency,
            plan != Plan.Free && gateway.IsConfigured && billing.Value.PriceIdFor(plan) is not null);
    }
}
