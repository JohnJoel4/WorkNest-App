namespace WorkNest.Domain.Billing;

public enum Plan { Free, Pro, Business }

public enum SubscriptionStatus { None, Incomplete, Trialing, Active, PastDue, Canceled }

/// <summary>Limits of a plan. A null limit means unlimited.</summary>
public sealed record PlanLimits(int? Seats, int? Projects, int? WorkItems);

public static class PlanCatalog
{
    public static PlanLimits LimitsFor(Plan plan) => plan switch
    {
        Plan.Free => new PlanLimits(5, 3, 500),
        Plan.Pro => new PlanLimits(25, 50, null),
        Plan.Business => new PlanLimits(null, null, null),
        _ => throw new ArgumentOutOfRangeException(nameof(plan)),
    };

    /// <summary>
    /// The plan whose limits apply. Paid access continues while a payment is being retried (PastDue) and
    /// ends when the subscription is canceled or never completed.
    /// </summary>
    public static Plan Effective(Plan plan, SubscriptionStatus status) =>
        status is SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue ? plan : Plan.Free;
}

/// <summary>
/// Billing state of one workspace. Deliberately not tenant-filtered: Stripe webhooks arrive without a user or
/// workspace context and look it up by customer or subscription id. All application access filters explicitly.
/// </summary>
public class Subscription
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Plan Plan { get; set; }
    public SubscriptionStatus Status { get; set; }
    public string? StripeCustomerId { get; set; }
    public string? StripeSubscriptionId { get; set; }
    public int Seats { get; set; }
    public DateTimeOffset? CurrentPeriodEnd { get; set; }
    public bool CancelAtPeriodEnd { get; set; }

    /// <summary>Stripe creation time (unix seconds) of the newest subscription event applied; older events are ignored.</summary>
    public long LastEventCreated { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Every Stripe event received, keyed by Stripe's event id for idempotency.</summary>
public class StripeEventRecord
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public long Created { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }

    /// <summary>applied, ignored_stale, ignored_unknown_workspace, ignored_type or failed.</summary>
    public string? Outcome { get; set; }
}
