using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WorkNest.Application.Abstractions;
using WorkNest.Application.Common;
using WorkNest.Domain.Billing;

namespace WorkNest.Application.Billing;

/// <summary>
/// Applies Stripe events to subscription state. Events are verified, recorded by id (idempotent), applied
/// only if newer than what is already known (out-of-order safe) and never trusted for anything beyond
/// state that Stripe owns. No user context exists here, so workspaces are resolved from event data.
/// </summary>
public sealed class StripeWebhookService(IAppDbContext db, IOptions<BillingOptions> options, TimeProvider clock)
{
    public async Task<string> HandleAsync(string payload, string? signatureHeader, CancellationToken ct)
    {
        StripeSignature.Verify(signatureHeader, payload, options.Value.WebhookSecret, clock.GetUtcNow());
        return await ProcessAsync(payload, ct);
    }

    /// <summary>Processes an already authenticated payload (also used by the Development simulator).</summary>
    public async Task<string> ProcessAsync(string payload, CancellationToken ct)
    {
        using var doc = ParseOrThrow(payload);
        var root = doc.RootElement;
        var id = Str(root, "id") ?? throw Bad();
        var type = Str(root, "type") ?? throw Bad();
        var created = root.TryGetProperty("created", out var c) && c.TryGetInt64(out var cv) ? cv : 0;
        var obj = root.TryGetProperty("data", out var data) && data.TryGetProperty("object", out var o) ? o : throw Bad();

        // One delivery at a time per event id: concurrent duplicates wait, then see the finished record.
        await using var exclusive = await db.BeginExclusiveAsync($"stripe-event:{id}", ct);
        var record = await db.StripeEvents.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (record is { ProcessedAt: not null })
        {
            return "duplicate";
        }

        if (record is null)
        {
            record = new StripeEventRecord { Id = id, Type = type, Created = created, ReceivedAt = clock.GetUtcNow() };
            db.StripeEvents.Add(record);
            await db.SaveChangesAsync(ct);
        }

        var outcome = type switch
        {
            "checkout.session.completed" => await OnCheckoutCompletedAsync(obj, ct),
            "customer.subscription.created" or "customer.subscription.updated" => await OnSubscriptionAsync(obj, created, deleted: false, ct),
            "customer.subscription.deleted" => await OnSubscriptionAsync(obj, created, deleted: true, ct),
            "invoice.payment_failed" => await OnPaymentFailedAsync(obj, created, ct),
            _ => "ignored_type",
        };

        record.Outcome = outcome;
        record.ProcessedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await exclusive.CommitAsync(ct);
        return outcome;
    }

    private async Task<string> OnCheckoutCompletedAsync(JsonElement session, CancellationToken ct)
    {
        var customer = Str(session, "customer");
        var subscriptionId = Str(session, "subscription");
        var workspaceId = await ResolveWorkspaceAsync(session, Str(session, "client_reference_id"), subscriptionId, customer, ct);
        if (workspaceId is null)
        {
            return "ignored_unknown_workspace";
        }

        var row = await GetOrCreateAsync(workspaceId.Value, ct);
        row.StripeCustomerId = customer ?? row.StripeCustomerId;
        if (row.Status is SubscriptionStatus.None or SubscriptionStatus.Canceled && subscriptionId is not null)
        {
            row.StripeSubscriptionId = subscriptionId;
            row.Status = SubscriptionStatus.Incomplete; // the subscription event carries the real status
        }

        row.UpdatedAt = clock.GetUtcNow();
        return "applied";
    }

    private async Task<string> OnSubscriptionAsync(JsonElement sub, long created, bool deleted, CancellationToken ct)
    {
        var subscriptionId = Str(sub, "id");
        var customer = Str(sub, "customer");
        var workspaceId = await ResolveWorkspaceAsync(sub, null, subscriptionId, customer, ct);
        if (workspaceId is null)
        {
            return "ignored_unknown_workspace";
        }

        var row = await GetOrCreateAsync(workspaceId.Value, ct);
        if (created < row.LastEventCreated)
        {
            return "ignored_stale";
        }

        // Another subscription of the same workspace must not overwrite or cancel the current one.
        var current = row.Status is SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue;
        if (row.StripeSubscriptionId is not null && row.StripeSubscriptionId != subscriptionId && (deleted || current))
        {
            return "ignored_other_subscription";
        }

        var item = sub.TryGetProperty("items", out var items) && items.TryGetProperty("data", out var arr) && arr.GetArrayLength() > 0 ? arr[0] : default;
        var priceId = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("price", out var price) ? Str(price, "id") : null;
        var plan = options.Value.PlanForPrice(priceId);

        row.StripeCustomerId = customer ?? row.StripeCustomerId;
        row.StripeSubscriptionId = subscriptionId ?? row.StripeSubscriptionId;
        if (deleted)
        {
            row.Status = SubscriptionStatus.Canceled;
            row.CancelAtPeriodEnd = false;
        }
        else
        {
            if (plan is null)
            {
                return "ignored_unknown_price";
            }

            row.Plan = plan.Value;
            row.Status = MapStatus(Str(sub, "status"));
            row.CancelAtPeriodEnd = sub.TryGetProperty("cancel_at_period_end", out var cancel) && cancel.ValueKind == JsonValueKind.True;
            if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("quantity", out var q) && q.TryGetInt32(out var seats))
            {
                row.Seats = seats;
            }

            var end = sub.TryGetProperty("current_period_end", out var top) ? top : item.ValueKind == JsonValueKind.Object && item.TryGetProperty("current_period_end", out var inner) ? inner : default;
            if (end.ValueKind == JsonValueKind.Number && end.TryGetInt64(out var unix))
            {
                row.CurrentPeriodEnd = DateTimeOffset.FromUnixTimeSeconds(unix);
            }
        }

        row.LastEventCreated = created;
        row.UpdatedAt = clock.GetUtcNow();
        return "applied";
    }

    private async Task<string> OnPaymentFailedAsync(JsonElement invoice, long created, CancellationToken ct)
    {
        var subscriptionId = Str(invoice, "subscription") ?? (invoice.TryGetProperty("parent", out var p) && p.TryGetProperty("subscription_details", out var d) ? Str(d, "subscription") : null);
        if (subscriptionId is null)
        {
            return "ignored_type";
        }

        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.StripeSubscriptionId == subscriptionId, ct);
        if (row is null)
        {
            return "ignored_unknown_workspace";
        }

        if (created < row.LastEventCreated)
        {
            return "ignored_stale";
        }

        if (row.Status == SubscriptionStatus.Active)
        {
            row.Status = SubscriptionStatus.PastDue;
        }

        row.LastEventCreated = created;
        row.UpdatedAt = clock.GetUtcNow();
        return "applied";
    }

    private async Task<Guid?> ResolveWorkspaceAsync(JsonElement obj, string? clientReference, string? subscriptionId, string? customerId, CancellationToken ct)
    {
        var candidates = new List<string?> { clientReference };
        if (obj.TryGetProperty("metadata", out var meta) && meta.ValueKind == JsonValueKind.Object)
        {
            candidates.Add(Str(meta, "workspace_id"));
        }

        foreach (var text in candidates)
        {
            if (Guid.TryParse(text, out var id) && await db.Workspaces.AnyAsync(w => w.Id == id, ct))
            {
                return id;
            }
        }

        if (subscriptionId is not null)
        {
            var bySub = await db.Subscriptions.AsNoTracking().Where(s => s.StripeSubscriptionId == subscriptionId).Select(s => (Guid?)s.WorkspaceId).FirstOrDefaultAsync(ct);
            if (bySub is not null) return bySub;
        }

        return customerId is null ? null
            : await db.Subscriptions.AsNoTracking().Where(s => s.StripeCustomerId == customerId).Select(s => (Guid?)s.WorkspaceId).FirstOrDefaultAsync(ct);
    }

    private async Task<Subscription> GetOrCreateAsync(Guid workspaceId, CancellationToken ct)
    {
        var row = await db.Subscriptions.FirstOrDefaultAsync(s => s.WorkspaceId == workspaceId, ct);
        if (row is null)
        {
            row = new Subscription { Id = Guid.NewGuid(), WorkspaceId = workspaceId, Plan = Plan.Free, Status = SubscriptionStatus.None, UpdatedAt = clock.GetUtcNow() };
            db.Subscriptions.Add(row);
        }

        return row;
    }

    private static SubscriptionStatus MapStatus(string? stripeStatus) => stripeStatus switch
    {
        "active" => SubscriptionStatus.Active,
        "trialing" => SubscriptionStatus.Trialing,
        "past_due" => SubscriptionStatus.PastDue,
        "incomplete" => SubscriptionStatus.Incomplete,
        _ => SubscriptionStatus.Canceled, // canceled, unpaid, incomplete_expired, paused
    };

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static JsonDocument ParseOrThrow(string payload)
    {
        try
        {
            return JsonDocument.Parse(payload);
        }
        catch (JsonException)
        {
            throw Bad();
        }
    }

    private static AppException Bad() => new("invalid_event", "Malformed Stripe event.", 400);

    internal static string Unix(DateTimeOffset t) => t.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
}
