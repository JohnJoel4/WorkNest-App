# ADR 0005: Stripe billing with a single entitlement service

Status: Accepted for the prototype (implemented in Milestone 4) · Date: 2026-12-13

## Context
Billing is launch-blocking, and plan limits must be enforced server-side. Live Stripe activation is deferred.

## Decision
- Stripe Checkout and Customer Portal for payment pages; WorkNest never handles card data.
- Stripe is the system of record for payment state. A local subscription record mirrors it and is updated only from verified webhooks, derived from the Stripe object rather than event order.
- Webhook events are persisted with their Stripe event ID before processing (idempotency), processed asynchronously with retry, and reconciled against Stripe daily.
- One entitlement service computes allowed features and limits from plan and subscription state. All limit checks go through it; the frontend only displays results.
- Plans, prices and Stripe price IDs are configuration. Test and live mode use the same code path.
- Billing is behind an interface so the provider can be faked in tests.

## Consequences
- Predictable, testable enforcement; limits cannot be bypassed from the UI.
- Requires a reliable background processing mechanism (ADR 0006).

## Implementation notes (Milestone 4)
- `Subscription` (one row per workspace) and `StripeEventRecord` are deliberately not tenant-filtered because webhooks carry no user context. All application reads filter by workspace explicitly.
- Webhook: HMAC-SHA256 signature over `timestamp.payload` with a 5-minute tolerance, event id stored first (a unique-key race means a concurrent duplicate is acknowledged, not applied twice), events older than the newest applied one are ignored, and a cancellation of a different subscription cannot cancel the current one. Processing is synchronous inside the request; Stripe retries on failure, and a stored-but-unprocessed event is reprocessed on retry. A daily reconciliation job is not built yet.
- Effective plan: Active, Trialing and PastDue keep paid limits; Canceled, Incomplete and None fall back to Free. Existing data is never deleted on downgrade; only creating more is blocked (HTTP 402, code `plan_limit_reached`).
- Limit check and insert run in one transaction holding a per-workspace PostgreSQL advisory lock (`IAppDbContext.BeginExclusiveAsync`), so simultaneous requests cannot exceed a limit. Covered by a concurrency test.
- Seat quantity in Stripe follows the member count (best effort; failures are logged and never block membership changes).
- `StripeGateway` talks to the Stripe REST API with a test-mode secret key only. With no key, billing is off. It has not been run against the real Stripe API from the build environment; the owner verifies it once with test keys (see README, Billing).
- Development only: `Billing:EnableSimulator` lets the Owner post synthetic subscription events through the same handler, so the upgrade and downgrade flows can be exercised without Stripe.
