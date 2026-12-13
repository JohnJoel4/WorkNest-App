# ADR 0005: Stripe billing with a single entitlement service

Status: Proposed (confirmed at Milestone 0 review) · Date: 2026-12-13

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
