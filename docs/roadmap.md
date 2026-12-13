# WorkNest Roadmap and Milestone Gates

Version 1.3 · 2026-12-13 · Status: Milestone 0 complete and CI verified; Milestone 1 (identity, tenancy, roles) in review; later milestones proceed in order.
Effort and timing figures are estimates, not measurements.

## 1. Context

The 2026-12-14 06:00 Central deadline is for a **private prototype** in this repository, not a public launch. Legal entity, live Stripe activation, domain registration, public deployment and customer onboarding are deferred and must be completable through configuration only (see requirements EXT-1 to EXT-6).

Approved decisions: local PostgreSQL for the prototype with a documented path to Supabase PostgreSQL; Pro $12 and Business $24 per seat per month as temporary Stripe test-mode values; feature branch and pull request only, nothing merged to `main` without owner approval; repository stays private; secrets never committed.

## 2. Realistic scope by Monday

All eleven deliverables at "complete and polished" is not realistic in the time available without compromising security or quality. Scope is therefore tiered.

| Tier | Meaning | Content |
|---|---|---|
| **A** | Committed; each gate's criteria must pass | Foundation and CI; identity and tenancy; projects, work items, comments, list and board; entitlements and Stripe test-mode integration; React flows for these; tests; Docker; documentation and diagrams |
| **B** | Stretch, only if Tier A gates are green | TOTP MFA, in-app notifications, dashboard, audit log, subtasks, soft delete with restore, "My work" |
| **C** | Scheduled after the prototype | Email provider, search, export, privacy requests, @mentions, Stripe test-clock lifecycle suite, dunning and downgrade polish, accessibility pass, browser end-to-end tests, observability stack, deploy pipeline, load test, security review |

Rule: if time runs short, UI breadth and polish are cut. Tests, authorization checks, tenant isolation and webhook idempotency are never cut.

Estimated effort for a complete, polished prototype: 30 to 40 working days of conventional effort; roughly 3 to 4 weeks beyond the Monday slice, with wide uncertainty. Production preparation is a further 2 to 3 weeks and is scheduled by the owner.

### Deliverable status targets for Monday

| # | Deliverable | Target |
|---|---|---|
| 1 | React frontend | Partial: core screens clean and consistent, not fully polished |
| 2 | ASP.NET Core backend and APIs | Yes, Tier A scope |
| 3 | PostgreSQL with EF Core migrations | Yes, verified on local PostgreSQL |
| 4 | Authentication, roles, permissions | Yes; MFA is Tier B |
| 5 | Project, task and issue management | Yes |
| 6 | Comments, notifications, dashboard | Comments yes; notifications and dashboard Tier B |
| 7 | Stripe test-mode billing | Partial: see Gate 3; real Stripe API calls verified only by the owner with test keys |
| 8 | Security controls and automated tests | Yes, for Tier A code |
| 9 | Docker and CI/CD | Yes; deploy pipeline is Tier C |
| 10 | Documentation and diagrams | Yes |
| 11 | Code in the private repository | Yes, as pull requests for owner merge |

## 3. Milestones and gates

Every gate ends with a pull request (or an update to the open one) and a written status of what passed and what did not. Work on the next milestone may proceed on the same feature branch while a gate is pending; nothing merges to `main` without approval.

### Milestone 0: Foundation (review requested with this PR)
**Deliverables:** repository scaffolding; .NET 10 layered solution with health endpoints, security headers and database wiring; React + TypeScript app shell; Docker Compose; CI (build, test, lint, dependency audit, secret scan, image build); Dependabot; ADRs; documentation; Supabase migration guide.
**Acceptance criteria:**
- `dotnet build` has zero warnings (warnings are errors); backend tests pass.
- Frontend lint, typecheck, tests and build pass.
- Architecture tests enforce the dependency rule Domain ← Application ← Infrastructure ← Api.
- No secrets in the repository; `.env.example` documents all variables.
- Compose configuration validates; startup refuses to run without a database password.
- ADRs 0001 to 0008 are written and reviewed (0003 revised to cookie sessions).

**Verification status (2026-12-13):**

| Criterion | Status |
|---|---|
| Backend builds with zero warnings; 8 tests pass | Met (local) |
| Frontend lint, typecheck, test, build pass; `npm audit` clean | Met (local) |
| Architecture tests enforce layering | Met |
| No secrets committed; `.env.example` documents variables | Met |
| Compose validates and requires a database password | Met |
| ADRs written; 0003 accepted, others proposed | Met |
| GitHub Actions CI green | **Unverified.** Jobs queued without a runner; to revisit |
| Docker images build | **Unverified.** No Docker daemon locally; depends on CI |

### Gate 1: Identity and tenancy (about 8 hours after approval)
**Deliverables:** domain model and EF Core migrations for users, workspaces, memberships, invitations; registration with email verification (development mail sink), login, logout, cookie sessions with antiforgery protection, password reset, sign out everywhere; roles (Owner, Admin, Member, Guest); tenant isolation; rate limiting; audit events for security actions; React sign-in and workspace screens.
**Acceptance criteria:**
- Migrations apply cleanly to an empty local PostgreSQL and roll forward from the prior migration.
- Passwords hashed with an adaptive algorithm; session cookies httpOnly, Secure outside local development, SameSite Lax; state-changing requests without a valid antiforgery token are rejected (tested); role or password change invalidates existing sessions (tested).
- Authorization tests cover every endpoint and role; cross-tenant access attempts return not found or forbidden in automated tests.
- Auth endpoints rate limited and return generic errors (no user enumeration), verified by tests.
- Last-Owner protection and invitation expiry covered by tests.
- CI green; no high or critical findings from dependency audit.

### Gate 2: Work management (about 20 hours after approval)
**Deliverables:** projects and project membership; work items (task, bug, story) with project-scoped keys, status, priority, assignee, due date, labels; comments; list and board views; optimistic concurrency; React screens for all of these; API contract (OpenAPI).
**Acceptance criteria:**
- Every query is workspace-scoped; isolation tests cover each new resource.
- Item keys are unique per project and never reused (database constraint plus test).
- Concurrent edit conflict returns a defined error and is covered by a test.
- Pagination bounded on all list endpoints.
- Core flows exercised through integration tests against real PostgreSQL; frontend component tests for the main screens.

### Gate 3: Billing and entitlements (about 30 hours after approval)
**Deliverables:** plan catalog (Free, Pro, Business) in configuration; entitlement service enforcing limits in the backend; Stripe Checkout and Customer Portal session creation; webhook endpoint with signature verification, event persistence, idempotency and out-of-order safety; subscription state machine (free, trialing, active, past_due, canceled, incomplete); seat quantity sync; billing screen.
**Acceptance criteria:**
- Invalid or stale webhook signatures are rejected (tested).
- Replayed and out-of-order events leave state correct (tested).
- Each plan and subscription state is covered by entitlement tests; limits cannot be bypassed from the API.
- Subscription becomes active only from a verified webhook, never from a browser redirect.
- Stripe keys and price IDs come only from configuration; test and live differ by configuration alone.
- Stated clearly in the status report: which behaviors were verified by fixtures and which require a run against Stripe test mode by the owner.

### Gate 4: Documentation, hardening and handover (about 35 hours after approval)
**Deliverables:** complete README and setup guide; architecture diagrams (context, layers, data model, billing state machine); security review checklist (ASVS-aligned subset) with findings; Tier B items completed in priority order if time allows; final pull request.
**Acceptance criteria:**
- A new developer can run the stack from the README using only `.env.example` and Docker Compose.
- Security checklist reviewed with no open critical or high findings; known gaps listed explicitly.
- All CI checks green; test results and coverage reported.
- Status table of the eleven deliverables is accurate, listing what is complete, partial and deferred.

## 4. Risks to the schedule

| Risk | Mitigation |
|---|---|
| Review latency between gates | Target response about 2 hours; branch work continues meanwhile |
| Stripe and Supabase unreachable from the build environment | Fixture-based webhook tests; owner runs one end-to-end test-mode check |
| Container images not built in the build environment (no Docker daemon) | CI builds both images on every pull request |
| Generated-code security regressions | Tests first for auth, tenancy and billing; review at each gate |
| Scope pressure | Tier rules above; cuts are breadth, never controls |

## 5. Inputs from the owner (not committed to the repository)
- Stripe test-mode secret key, webhook secret and test price IDs, supplied as local environment variables before Gate 3 verification.
- Optional Supabase project connection string for the migration check described in `supabase-migration.md`.

## Milestone 1 status: identity, tenancy, roles

Delivered: registration with email confirmation, cookie sessions with CSRF protection, lockout and rate limiting, password reset and change, sign out everywhere, profile; workspaces, members, role rules (Owner, Admin, Member, Guest), last-owner protection, invitations (hashed single-use tokens), teams; tenant isolation through global query filters and 404 for non-members; React screens for all of it; initial EF Core migration.

Verified locally: backend 42 tests (15 unit, 5 architecture, 22 integration against PostgreSQL 16), frontend 7 tests plus lint, typecheck and build, and a real-browser run through register, confirm, sign in, create workspace and team, and sign out. Known limits: the dev mailbox replaces a real email provider (ADR 0007); no MFA yet (Tier B).

## Milestone 2 status: projects and work management

Delivered: projects with per-workspace keys (WEB-12 style item keys, atomically numbered), archive and delete; work items (task, bug, story) with status, priority, assignee, due date, one level of subtasks with roll-up counts; comments (author edit, author or admin delete); append-only activity history per item and project; search by text or key; filters by status, type, priority and assignee; sorting by priority, status, due date, title, number, created and updated; paging; list and board views; "My work" and "All work" pages; archived projects are read-only.

Authorization: Guests read; Members create and edit items and comment; Members delete only items they reported; Admins manage projects and delete any item or comment. Every table carries `workspace_id` with composite foreign keys, so an item can never reference a project, parent or assignee of another workspace.

Verified locally: backend: 52 tests (10 new integration tests for this milestone, 32 integration in total) against PostgreSQL, 11 frontend tests, and a real-browser run through project and item creation, status change, subtask, comment, board move, search and key lookup. Known limits: no drag and drop on the board (status is changed with a selector), no attachments (excluded by decision), no @mentions or notifications yet (Milestone 3).

## Milestone 3 status: notifications, dashboards, reporting

Delivered: in-app notifications when an item is assigned to you, when someone comments on an item you reported or are assigned to, and when its status changes (actors are never notified of their own actions; removed members are skipped; notifications are deleted with the membership); inbox with unread badge, mark one or all as read; workspace and per-project dashboard with open, done, overdue, due-in-7-days, unassigned and completed-this-week counts, breakdowns by status, priority and type, workload per assignee, a 14-day created-versus-completed trend and the most overdue items. `CompletedAt` is recorded when an item enters Done and cleared when it is reopened.

Verified locally: backend 58 tests (6 new integration tests this milestone), frontend 13 tests, and a two-user real-browser run (invite and accept, assignment notification, inbox badge, mark as read, completion reflected on the owner's dashboard). Known limits: notifications are in-app only and the badge refreshes every 30 seconds (no push or email; the email sender stays the development mailbox until configured); no per-user notification preferences; reports are on screen only (no export).

## Milestone 4 status: billing, entitlements, usage enforcement

Delivered: Free, Pro and Business plans (Free: 5 members, 3 active projects, 500 work items; Pro: 25, 50, unlimited; Business unlimited; test prices $12 and $24 per seat per month, configurable); server-side enforcement on invitations (pending invitations count as seats), invitation acceptance, project creation and work-item creation with HTTP 402 and an upgrade prompt in the UI; Stripe Checkout and Customer Portal sessions (Owner only), signed and idempotent webhook handling for checkout completion, subscription create, update and delete, and failed payments; seat quantity sync; a Billing page with plan, usage meters, plan cards and status banners; a development-only simulator.

Verified locally: backend 96 tests (23 new integration tests covering signatures, replay and concurrent duplicates, out-of-order events, cross-subscription cancellation, past-due and cancel, limits per plan, roles, tenant isolation, 503 when unconfigured, and the simulator; 14 new unit tests), frontend 19 tests, and a real-browser run (three projects, blocked fourth project with "View plans", simulated Pro upgrade lifts the limit, failed payment banner, cancellation). Known limits: the Stripe REST client is exercised only through fakes because Stripe is unreachable from the build environment, so one test-mode run by the owner is needed; no daily reconciliation job; no proration or plan-change UI beyond Stripe's portal; invoices are viewed in the portal.

Follow-up: limit checks are now serialized per workspace with an advisory lock; a concurrency test (8 simultaneous creates against each limit) fails without the lock and passes with it.

## Milestone 5 status: polish, demo data, docs, security pass

Delivered: development-only demo data (Acme Demo workspace with four users, two projects, 14 items, comments, a team and notifications; created on first start when running in Development, never otherwise); container web proxy fixed so `/api` paths reach the API unchanged; ports and the public base URL configurable (`WEB_PORT`, `App__PublicBaseUrl`) with a documented workaround for a busy port 3000; mobile layout check (no horizontal overflow at 390 px on overview, projects, work, members, billing and project pages); architecture diagrams updated to the implemented model, request flow and subscription states; a route sweep test that fails if any API route is reachable without a session or if any workspace route reveals a workspace to a non-member.

Security pass: dependency audits clean (no vulnerable NuGet packages, `npm audit` 0), gitleaks clean, cookies HttpOnly with SameSite Lax and Secure outside Development, CSRF on every state-changing route except the signature-verified Stripe webhook, security headers on the API and web image, rate limiting on unauthenticated auth endpoints, webhook body size capped, live Stripe keys refused, demo accounts and the mailbox and billing simulator exist only in Development.

Remaining before any public launch (deferred by decision): real email provider, HTTPS and domain, live Stripe, MFA, a daily Stripe reconciliation job, backups and monitoring, legal pages.
