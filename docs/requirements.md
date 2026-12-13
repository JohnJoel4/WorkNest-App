# WorkNest Requirements Specification

Version 1.1 (draft for approval) · 2026-12-13 · Companion to `product-brief.md`
**[ASSUMPTION]** = not yet confirmed. Keywords MUST/SHOULD/MAY follow RFC 2119. IDs are stable for traceability.

## 0. Delivery stages and priorities
Monday 2026-12-14 06:00 Central delivers a private prototype (see `roadmap.md`). Requirements carry a priority: **P0** committed for Monday, **P1** stretch for Monday, **P2** follows the prototype. Unlabeled requirements are P0 for the stated area unless `roadmap.md` assigns them otherwise. Security, tenant isolation, data integrity and billing correctness are never traded for breadth.

## 1. Glossary
- **Workspace**: tenant boundary and billing account. All data belongs to exactly one workspace.
- **Member**: a user's membership in a workspace. A **seat** is a billable member (Guests are free **[ASSUMPTION]**).
- **Project / Task**: container of work / unit of work (one level of subtasks).
- **Entitlement**: a plan-derived permission or limit (e.g. max members, audit retention).

## 2. Roles and permissions

Workspace roles: Owner, Admin, Member, Guest. Project roles: Project Admin, Editor, Commenter, Viewer.

| Capability | Owner | Admin | Member | Guest |
|---|---|---|---|---|
| Manage subscription and billing | ✓ | | | |
| Delete workspace, transfer ownership | ✓ | | | |
| Invite/remove members, change roles | ✓ | ✓ (not Owners) | | |
| View audit log, export data | ✓ | ✓ | | |
| Create projects | ✓ | ✓ | ✓ | |
| See projects | all | all | public + joined | shared only |
| Task actions | per project role | per project role | per project role | max Commenter |

Rules:
- **AUTHZ-1** Authorization MUST be enforced server-side on every request; UI hiding is not security.
- **AUTHZ-2** Every query MUST be scoped by workspace (EF Core global query filter plus tests that attempt cross-tenant access).
- **AUTHZ-3** Deny by default; effective permission = workspace role ∩ project role ∩ plan entitlement.
- **AUTHZ-4** A workspace MUST always have at least one Owner.
- **AUTHZ-5** Role changes, removal and password changes take effect on the next request (security-stamp validation on cookie sessions, ADR 0003).

## 3. Functional requirements: product

### Identity and access
- **US-01** Sign up with email and password; email verification (link valid 24 h) before workspace creation.
- **US-02** Log in, log out, reset password. Generic error messages (no user enumeration); reset tokens single-use, 1 h; rate-limited.
- **US-03** TOTP MFA with recovery codes. Business plan: Admins can enforce MFA.
- **US-04** View and revoke active sessions.

### Workspaces and members
- **US-10** Create a workspace and become Owner.
- **US-11** Admin invites by email with a role; invites expire in 7 days and can be revoked. Invites that exceed plan seat limits are blocked with an upgrade prompt.
- **US-12** Admin changes roles and removes members; access ends immediately, work remains and is reassignable.
- **US-13** Owner transfers ownership or deletes the workspace (confirmation, 30-day grace). Deleting a workspace with an active subscription cancels it first.

### Projects and tasks
- **US-20** Member creates a project (name, description, workspace-visible or private).
- **US-21** Project Admin manages project members and roles, including Guests.
- **US-22** Project Admin archives and restores projects.
- **US-29** Work items have a type (task, bug, story) and a project-scoped key (e.g. WN-123, unique per project, never reused).
- **US-30** Editor creates, edits, deletes tasks (title, description, assignee, status, priority, due date, labels).
- **US-31** One level of subtasks.
- **US-32** Comments and @mentions with notifications.
- **US-33** Kanban board with persisted ordering.
- **US-34** "My work": all tasks assigned to me across projects.
- **US-36** Per-task activity history.
- **US-37** Concurrent edits never silently overwrite (optimistic concurrency with a conflict prompt).

### Notifications, search, admin, data
- **US-40/41** In-app and email notifications (assignment, mentions, comments, due soon); per-event email preference (instant, daily digest, off).
- **US-50** Search tasks and projects; results never include inaccessible items.
- **US-60** Audit log of security events (auth, MFA, invites, role changes, exports, deletions, billing changes). Retention per plan.
- **US-61** Workspace export (JSON and CSV), asynchronous, download link valid 24 h. Plan-gated.
- **US-62** Restore deleted tasks and projects within 30 days; purge afterwards.
- **US-63** Personal data export and account deletion (privacy requests). P2.
- **US-70** Dashboard: open items by status, overdue, assigned to me, recent activity, scoped to accessible projects. P1.

## 4. Functional requirements: billing and subscriptions

Stripe is the system of record for payment, invoices and subscription state. WorkNest stores a synchronized copy used for entitlement decisions. Card data never touches WorkNest servers (Stripe-hosted Checkout and Portal only).

### Plans and catalog
- **BILL-1** Plans Free, Pro, Business defined as Stripe Products and Prices (monthly; annual **[ASSUMPTION]** Phase 1.1). Plan limits live in one versioned entitlements table, not scattered in code.
- **BILL-2** Each workspace has exactly one subscription state: `free`, `trialing`, `active`, `past_due`, `canceled`, `incomplete`.
- **BILL-3** Seat-based pricing: billed quantity = billable members; seat changes sync to Stripe with proration.

### Lifecycle
- **BILL-10** Checkout: Owner upgrades via Stripe Checkout; subscription becomes active only after verified webhook, not on redirect.
- **BILL-11** Renewal: automatic; success and failure reflected via webhooks.
- **BILL-12** Cancellation: at period end by default; access continues until period end, then workspace moves to Free.
- **BILL-13** Upgrade: immediate with proration; entitlements apply as soon as payment succeeds.
- **BILL-14** Downgrade: takes effect at period end. If usage exceeds new limits, the workspace enters a read-restricted state for the excess (no data deleted); Owner is warned before and after.
- **BILL-15** Invoices and receipts: Stripe-hosted, listed in the billing screen; invoice emails from Stripe.
- **BILL-16** Payment failure (dunning): Stripe Smart Retries, email to billing contact, in-app banner; `past_due` grace period 14 days **[ASSUMPTION]** with full access, then restricted to read-only, then downgrade to Free. Data is never deleted for non-payment.
- **BILL-17** Self-service: Stripe Customer Portal for payment method, invoices, cancellation (plan changes via WorkNest to keep seat and entitlement logic consistent).
- **BILL-18** Tax: US sales tax handling decided before launch (Stripe Tax or documented exemption analysis). **[GAP]**

### Webhooks and integrity
- **BILL-20** Webhook endpoint verifies Stripe signature; rejects unsigned or stale events.
- **BILL-21** Handlers are idempotent: processed event IDs stored; replays and out-of-order delivery are safe (state derived from Stripe object, not event order).
- **BILL-22** Events persisted before processing and processed asynchronously with retry and dead-letter alerting.
- **BILL-23** Daily reconciliation job compares Stripe subscriptions with local state and alerts on drift.
- **BILL-24** Stripe API calls use idempotency keys; keys and webhook secrets are stored as secrets, test and live separated.
- **BILL-25** Required events (minimum): `checkout.session.completed`, `customer.subscription.created|updated|deleted`, `invoice.paid`, `invoice.payment_failed`, `invoice.finalized`, `customer.updated`.

### Entitlement enforcement
- **ENT-1** All limits and plan-gated features MUST be enforced in the backend application layer through a single entitlement service; the frontend only reflects it.
- **ENT-2** Limits enforced at write time: members/seats, active projects, history, audit retention, export, MFA enforcement. Violations return a distinct error (HTTP 402/403 with machine-readable code).
- **ENT-3** Entitlement checks are covered by automated tests per plan and per state (including `past_due`, `canceled`).
- **ENT-4** Plan or state changes write an audit event.

## 5. Non-functional requirements

### Availability and reliability
- **NFR-AV-1** Monthly availability SLO 99.9% (about 43 min/month), excluding announced maintenance.
- **NFR-AV-2** Zero-downtime deploys; backward-compatible migrations (expand, migrate, contract).
- **NFR-AV-3** Health/readiness endpoints; automatic restart.
- **NFR-AV-4** Email and Stripe outages degrade gracefully via outbox and retry; core task operations stay available.

### Durability and integrity
- **NFR-DATA-1** RPO ≤ 5 min (Postgres point-in-time recovery; requires a Supabase plan/add-on that provides it, to be verified).
- **NFR-DATA-2** RTO ≤ 4 h for total database loss; ≤ 1 h for a logical restore.
- **NFR-DATA-3** Independent daily encrypted logical backups retained 30 days; restore drill monthly and before launch.
- **NFR-DATA-4** Database constraints (FK, NOT NULL, unique, check) enforce invariants.
- **NFR-DATA-5** Multi-step writes are transactional; external side effects via transactional outbox.
- **NFR-DATA-6** Optimistic concurrency on mutable aggregates; UTC timestamps; created/updated metadata everywhere.

### Performance and scalability
- **NFR-PERF-1** API p95 ≤ 300 ms, p99 ≤ 1 s at design load.
- **NFR-PERF-2** Web LCP ≤ 2.5 s, INP ≤ 200 ms.
- **NFR-PERF-3** Design load for year one **[ASSUMPTION]**: 1,000 workspaces, 10,000 users, 2M tasks, 100 req/s peak.
- **NFR-PERF-4** Cursor pagination with maximum page size on all lists. Stateless, horizontally scalable API.

### Security
- **NFR-SEC-1** OWASP ASVS Level 2 baseline.
- **NFR-SEC-2** TLS 1.2+, HSTS, encryption at rest; MFA secrets encrypted at field level.
- **NFR-SEC-3** Adaptive password hashing; breached-password check **[ASSUMPTION]**.
- **NFR-SEC-4** ASP.NET Core Identity with httpOnly, Secure, SameSite=Lax cookie sessions (sliding plus absolute expiry), antiforgery tokens on state-changing requests, security-stamp revocation (ADR 0003).
- **NFR-SEC-5** Rate limiting on auth, write and webhook-adjacent endpoints; lockout with backoff.
- **NFR-SEC-6** Server-side validation, sanitized rich text, strict CSP, parameterized queries only.
- **NFR-SEC-7** No secrets in the repository; secret scanning, dependency scanning and static analysis in CI. Separate secrets per environment.
- **NFR-SEC-8** Least-privilege database roles; Supabase public data API disabled or locked by row-level security since the .NET API is the only data path.
- **NFR-SEC-9** Security logging without PII or secrets; PCI scope limited to SAQ A (Stripe-hosted payment pages).
- **NFR-SEC-10** Independent penetration test or structured security review before public launch; vulnerability disclosure contact published.

### Privacy and compliance
- **NFR-COMP-1** US data residency: database, backups, logs and email processing in US regions; sub-processor list published (Supabase, hosting, Stripe, email provider).
- **NFR-COMP-2** Terms of Service, Privacy Policy, DPA, refund and cancellation policy published before launch. **[GAP]**
- **NFR-COMP-3** Privacy-request handling (US-63) for GDPR/CCPA-style requests; retention: deleted data purged within 30 days, from backups within 60.
- **NFR-COMP-4** Accessibility target WCAG 2.2 AA for core flows.
- **NFR-COMP-5** SOC 2 designed-for, not pursued in Release 1. HIPAA out of scope.
- **NFR-COMP-6** Transactional email compliance (SPF, DKIM, DMARC; unsubscribe for non-transactional mail).

### Operations and quality
- **NFR-OPS-1** Structured logs with correlation IDs; metrics and traces (OpenTelemetry); alerts on SLO burn, error rate, failed webhooks, failed backups, billing drift.
- **NFR-OPS-2** Runbooks for incidents, restore, webhook failure and billing disputes; on-call expectations defined for a one-person team.
- **NFR-QA-1** CI on every PR: build, lint, unit tests (xUnit, Vitest), integration tests against real Postgres, security scans.
- **NFR-QA-2** Coverage ≥ 80% on domain and application layers **[ASSUMPTION]**; authorization, tenant isolation, entitlement and webhook tests mandatory.
- **NFR-QA-3** End-to-end tests for core flows and the full billing lifecycle against Stripe test mode (including test clocks for renewal and failure).
- **NFR-QA-4** Environments: local (Docker Compose), staging, production. Protected main branch; migrations applied by pipeline only.

## 6. Architecture constraints for deferred business activities
- **EXT-1** No domain names, URLs, emails, price IDs or keys in code: all from configuration, validated at startup.
- **EXT-2** Stripe test and live modes differ only by configuration and secrets; the same code path runs both. Price IDs are configuration mapped to plans.
- **EXT-3** Email, storage and billing sit behind provider interfaces with a local/dev implementation (console email, local storage), so real providers are drop-in.
- **EXT-4** Environment-specific settings (CORS origins, cookie domain, base URLs) are configuration; the app is container-deployable to any US cloud host.
- **EXT-5** Legal pages and company details are content/config, not hardcoded.
- **EXT-6** Prototype runs fully offline except Stripe test API and an optional Supabase project.

## 6a. Architecture constraints for deferred features
- Attachments: storage behind an interface; no feature assumes absence of files.
- SSO, API, integrations: authentication and authorization layered so new principals (API tokens, SSO users) can be added without schema rework.
- Multi-region: tenant identifier and region attribute reserved, but a single US region at launch.

## 7. Missing requirements identified (now included above)
Tax handling, legal documents, dunning policy, downgrade-over-limit behavior, seat proration, billing contact and roles, Stripe reconciliation, webhook idempotency, transactional email deliverability, account and workspace deletion with active subscription, abuse prevention on the Free plan, support process and refund policy.

## 8. Open requirements decisions
Prototype inputs from owner: Stripe test keys, Supabase project or approval of local Postgres only.
Prices and seat model, plan limits, free trial, annual plans, grace period length, guests as free seats, tax approach. Tracked in the product brief.
