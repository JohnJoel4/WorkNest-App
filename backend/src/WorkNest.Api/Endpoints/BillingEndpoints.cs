using System.Text;
using WorkNest.Api.Contracts;
using WorkNest.Api.Http;
using WorkNest.Application.Billing;

namespace WorkNest.Api.Endpoints;

public static class BillingEndpoints
{
    private const int MaxWebhookBytes = 256 * 1024;

    public static void MapBillingEndpoints(this RouteGroupBuilder api, bool simulator)
    {
        var ws = api.MapGroup("/workspaces/{workspaceId:guid}/billing").RequireAuthorization().AddEndpointFilter<WorkspaceScopeFilter>();
        ws.MapGet("", (BillingService s, CancellationToken ct) => s.GetStatusAsync(ct));
        ws.MapPost("/checkout", async (CheckoutPlanRequest r, BillingService s, CancellationToken ct) => new { url = await s.StartCheckoutAsync(r.Plan, ct) });
        ws.MapPost("/portal", async (BillingService s, CancellationToken ct) => new { url = await s.OpenPortalAsync(ct) });
        if (simulator)
        {
            ws.MapPost("/simulate", async (SimulateRequest r, BillingService s, CancellationToken ct) => new { outcome = await s.SimulateAsync(r.Plan, r.Status, ct) });
        }

        // Called by Stripe, not by a browser: no cookie, no CSRF token; the signature is the credential.
        api.MapPost("/webhooks/stripe", async (HttpContext http, StripeWebhookService webhooks, CancellationToken ct) =>
        {
            if (http.Request.ContentLength is > MaxWebhookBytes)
            {
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }

            using var reader = new StreamReader(http.Request.Body, Encoding.UTF8);
            var payload = await reader.ReadToEndAsync(ct);
            if (payload.Length > MaxWebhookBytes)
            {
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }

            var outcome = await webhooks.HandleAsync(payload, http.Request.Headers["Stripe-Signature"].ToString(), ct);
            return Results.Ok(new { received = true, outcome });
        }).AllowAnonymous();
    }
}
