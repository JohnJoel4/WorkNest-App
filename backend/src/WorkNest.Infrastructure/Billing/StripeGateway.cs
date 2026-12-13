using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;
using WorkNest.Application.Billing;
using WorkNest.Application.Common;

namespace WorkNest.Infrastructure.Billing;

/// <summary>
/// Stripe REST client (form-encoded requests, bearer secret key). Test-mode keys only: a live key is refused
/// so that no real payment can ever be started from this prototype.
/// </summary>
public sealed class StripeGateway(HttpClient http, IOptions<BillingOptions> options) : IBillingGateway
{
    public bool IsConfigured => IsTestKey(options.Value.SecretKey);

    public async Task<string> CreateCheckoutSessionAsync(CheckoutRequest request, CancellationToken ct)
    {
        var priceId = options.Value.PriceIdFor(request.Plan)
            ?? throw new AppException("billing_not_configured", "No price is configured for this plan.", 503);
        var form = new List<KeyValuePair<string, string>>
        {
            new("mode", "subscription"),
            new("line_items[0][price]", priceId),
            new("line_items[0][quantity]", request.Seats.ToString(CultureInfo.InvariantCulture)),
            new("client_reference_id", request.WorkspaceId.ToString()),
            new("subscription_data[metadata][workspace_id]", request.WorkspaceId.ToString()),
            new("metadata[workspace_id]", request.WorkspaceId.ToString()),
            new("success_url", request.SuccessUrl),
            new("cancel_url", request.CancelUrl),
        };
        form.Add(request.ExistingCustomerId is { } customer ? new("customer", customer) : new("customer_email", request.CustomerEmail));
        return await PostForUrlAsync("checkout/sessions", form, ct);
    }

    public Task<string> CreatePortalSessionAsync(string customerId, string returnUrl, CancellationToken ct) =>
        PostForUrlAsync("billing_portal/sessions", [new("customer", customerId), new("return_url", returnUrl)], ct);

    public async Task UpdateSeatsAsync(string subscriptionId, int seats, CancellationToken ct)
    {
        using var get = await SendAsync(HttpMethod.Get, $"subscriptions/{Uri.EscapeDataString(subscriptionId)}", null, ct);
        using var doc = JsonDocument.Parse(await get.Content.ReadAsStringAsync(ct));
        var itemId = doc.RootElement.GetProperty("items").GetProperty("data")[0].GetProperty("id").GetString()!;
        using var _ = await SendAsync(HttpMethod.Post, $"subscription_items/{Uri.EscapeDataString(itemId)}",
            [new("quantity", seats.ToString(CultureInfo.InvariantCulture)), new("proration_behavior", "create_prorations")], ct);
    }

    private async Task<string> PostForUrlAsync(string path, List<KeyValuePair<string, string>> form, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Post, path, form, ct);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("url").GetString() ?? throw new AppException("billing_unavailable", "Stripe returned no URL.", 502);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, List<KeyValuePair<string, string>>? form, CancellationToken ct)
    {
        if (!IsConfigured)
        {
            throw new AppException("billing_not_configured", "Billing is not configured for this environment.", 503);
        }

        using var message = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.SecretKey);
        if (form is not null)
        {
            message.Content = new FormUrlEncodedContent(form);
        }

        var response = await http.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode)
        {
            response.Dispose();
            throw new AppException("billing_unavailable", "The payment provider rejected the request.", 502);
        }

        return response;
    }

    /// <summary>Only Stripe test-mode secret or restricted keys are accepted.</summary>
    public static bool IsTestKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) && (key.StartsWith("sk_test_", StringComparison.Ordinal) || key.StartsWith("rk_test_", StringComparison.Ordinal));
}

/// <summary>Used when no (valid test) key is configured; every call fails with a clear 503.</summary>
public sealed class UnconfiguredBillingGateway : IBillingGateway
{
    public bool IsConfigured => false;

    public Task<string> CreateCheckoutSessionAsync(CheckoutRequest request, CancellationToken ct) => throw NotConfigured();

    public Task<string> CreatePortalSessionAsync(string customerId, string returnUrl, CancellationToken ct) => throw NotConfigured();

    public Task UpdateSeatsAsync(string subscriptionId, int seats, CancellationToken ct) => throw NotConfigured();

    private static AppException NotConfigured() => new("billing_not_configured", "Billing is not configured for this environment.", 503);
}
