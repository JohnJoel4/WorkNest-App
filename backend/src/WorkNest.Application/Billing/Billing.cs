using WorkNest.Domain.Billing;

namespace WorkNest.Application.Billing;

/// <summary>Billing configuration. All values come from configuration so test and live Stripe differ only by settings.</summary>
public sealed class BillingOptions
{
    public const string Section = "Billing";

    /// <summary>Stripe price ids per paid plan, e.g. Billing:Prices:Pro. Empty means not configured.</summary>
    public Dictionary<string, string> Prices { get; set; } = [];

    /// <summary>Display prices in cents per seat per month (test-mode placeholders).</summary>
    public Dictionary<string, int> UnitAmountCents { get; set; } = new() { ["Pro"] = 1200, ["Business"] = 2400 };

    public string Currency { get; set; } = "usd";

    /// <summary>Stripe secret key (test mode only; live keys are refused). Environment variable Billing__SecretKey.</summary>
    public string? SecretKey { get; set; }

    /// <summary>Signing secret of the webhook endpoint. Environment variable Billing__WebhookSecret.</summary>
    public string? WebhookSecret { get; set; }

    /// <summary>Development only: lets the UI simulate Stripe events through the real webhook pipeline.</summary>
    public bool EnableSimulator { get; set; }

    public string? PriceIdFor(Plan plan) => Prices.TryGetValue(plan.ToString(), out var id) && !string.IsNullOrWhiteSpace(id) ? id : null;

    public Plan? PlanForPrice(string? priceId) =>
        priceId is null ? null : Enum.GetValues<Plan>().Cast<Plan?>().FirstOrDefault(p => p != Plan.Free && PriceIdFor(p!.Value) == priceId);
}

public sealed record CheckoutRequest(Guid WorkspaceId, Plan Plan, int Seats, string? ExistingCustomerId, string CustomerEmail, string SuccessUrl, string CancelUrl);

/// <summary>Everything WorkNest needs from Stripe; implemented with the Stripe REST API and replaced by fakes in tests.</summary>
public interface IBillingGateway
{
    bool IsConfigured { get; }
    Task<string> CreateCheckoutSessionAsync(CheckoutRequest request, CancellationToken ct);
    Task<string> CreatePortalSessionAsync(string customerId, string returnUrl, CancellationToken ct);
    Task UpdateSeatsAsync(string subscriptionId, int seats, CancellationToken ct);
}

public sealed record PlanInfo(Plan Plan, int? Seats, int? Projects, int? WorkItems, int UnitAmountCents, string Currency, bool Purchasable);

public sealed record UsageDto(int Seats, int Projects, int WorkItems);

public sealed record BillingStatusDto(
    Plan Plan, Plan EffectivePlan, SubscriptionStatus Status, bool CancelAtPeriodEnd, DateTimeOffset? CurrentPeriodEnd,
    UsageDto Usage, PlanInfo Limits, IReadOnlyList<PlanInfo> Plans, bool StripeConfigured, bool HasCustomer);
