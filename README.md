<div align="center">

# WorkNest

**Project and work management for small and mid-sized teams, built as a security-first multi-tenant SaaS.**

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![ASP.NET Core](https://img.shields.io/badge/ASP.NET_Core-Web_API-512BD4)
![React 19](https://img.shields.io/badge/React-19-149ECA?logo=react&logoColor=white)
![TypeScript](https://img.shields.io/badge/TypeScript-strict-3178C6?logo=typescript&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-EF_Core-4169E1?logo=postgresql&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?logo=docker&logoColor=white)
![CI](https://img.shields.io/badge/CI-GitHub_Actions-2088FF?logo=githubactions&logoColor=white)
![Stage](https://img.shields.io/badge/stage-private_prototype-orange)
![License](https://img.shields.io/badge/license-MIT-green)

<img src="docs/screenshots/light-desktop-03-overview.png" alt="WorkNest overview dashboard (light theme)" width="900">

</div>

> **Status: private prototype, not production ready.** Every feature below runs locally and is covered by automated tests, but the product has not been deployed, load tested or independently penetration tested. See [Known limitations](#known-limitations-and-remaining-production-work).

## Contents

- [Why WorkNest](#why-worknest)
- [Screenshots](#screenshots)
- [Feature status](#feature-status)
- [Architecture](#architecture)
- [Security architecture](#security-architecture)
- [Billing](#billing-stripe-test-mode)
- [Testing and verification](#testing-and-verification)
- [Getting started](#getting-started)
- [Configuration](#configuration)
- [API overview](#api-overview)
- [Repository layout](#repository-layout)
- [Engineering decisions](#engineering-decisions)
- [Known limitations and remaining production work](#known-limitations-and-remaining-production-work)
- [Documentation](#documentation)

## Why WorkNest

Small teams usually outgrow spreadsheets and chat threads long before they need a heavyweight enterprise planning suite. Existing tools tend to sit at one extreme: too loose to answer "who is doing what by when", or too configurable to adopt without an administrator.

WorkNest targets software teams, project-based organizations and small businesses with a deliberately narrow core: **projects, tasks and issues, comments, notifications and a dashboard, sold per seat**. The product vision is a tool that a team can start using in minutes, with limits and billing that are enforced by the server rather than suggested by the interface.

The project is also an engineering exercise in building a SaaS correctly from the start. The priorities, in order, were:

1. **Tenant isolation and security** before features.
2. **Data integrity**, enforced in the database as well as in code.
3. **Reliability and testability**: every milestone ships with automated tests and CI.
4. **Clean architecture** that keeps external services (email, Stripe, hosting) replaceable through configuration.

The work was delivered in gated milestones (foundation, identity and tenancy, work management, notifications and dashboards, billing, polish, UI redesign, security audit). The roadmap and gate criteria are in [docs/roadmap.md](docs/roadmap.md).

## Screenshots

All screenshots are captured from the running application with the development demo workspace ("Acme Demo"). The interface supports light and dark themes and adapts to tablet and phone widths.

### Desktop

<table>
<tr>
<td width="50%"><img src="docs/screenshots/light-desktop-03-overview.png" alt="Overview dashboard"><br><sub><b>Overview.</b> Open, done, overdue, due-soon and unassigned counts; work by status, priority and type; team workload; upcoming deadlines; recent activity; a 14-day created versus completed chart.</sub></td>
<td width="50%"><img src="docs/screenshots/dark-desktop-03-overview.png" alt="Overview dashboard in dark theme"><br><sub><b>Dark theme.</b> The same dashboard in the dark palette. The theme follows the system setting by default and the choice is remembered.</sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/light-desktop-07-project-board.png" alt="Kanban board"><br><sub><b>Project board.</b> Cards grouped by status with drag and drop between columns, plus a keyboard-accessible status menu on every card. Search, filters and sorting sit above the board.</sub></td>
<td><img src="docs/screenshots/dark-desktop-07-project-board.png" alt="Kanban board in dark theme"><br><sub><b>Board, dark theme.</b> Priority and status badges keep their meaning in both themes; colour pairs were checked against WCAG AA contrast.</sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/light-desktop-06-project-list.png" alt="Project list view"><br><sub><b>Project list view.</b> Project-scoped item keys (for example <code>API-3</code>), type, priority, assignee and due date in a sortable, filterable table.</sub></td>
<td><img src="docs/screenshots/light-desktop-14-item-detail.png" alt="Work item detail"><br><sub><b>Work item detail.</b> Editable fields, subtasks with roll-up counts, comments and an append-only activity history.</sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/light-desktop-04-inbox.png" alt="Notification inbox"><br><sub><b>Inbox.</b> In-app notifications for assignments, comments and status changes, with unread badge and mark-as-read.</sub></td>
<td><img src="docs/screenshots/light-desktop-10-members.png" alt="Members and roles"><br><sub><b>Members and roles.</b> Owner, Admin, Member and Guest roles, invitations and last-owner protection.</sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/light-desktop-12-billing.png" alt="Billing page"><br><sub><b>Billing.</b> Current plan, usage meters for seats, projects and work items, plan cards and status banners (Stripe test mode).</sub></td>
<td><img src="docs/screenshots/dark-desktop-12-billing.png" alt="Billing page in dark theme"><br><sub><b>Billing, dark theme.</b></sub></td>
</tr>
<tr>
<td colspan="2" align="center"><img src="docs/screenshots/light-desktop-01-login.png" alt="Sign in page" width="60%"><br><sub><b>Sign in.</b> Generic error messages, lockout after repeated failures and rate limiting; registration, email confirmation and password reset are available from this page.</sub></td>
</tr>
</table>

### Mobile

<table>
<tr>
<td width="25%"><img src="docs/screenshots/light-mobile-03-overview.png" alt="Mobile overview"><br><sub><b>Overview</b></sub></td>
<td width="25%"><img src="docs/screenshots/light-mobile-07-project-board.png" alt="Mobile board"><br><sub><b>Board</b> (horizontal scroll)</sub></td>
<td width="25%"><img src="docs/screenshots/light-mobile-14-item-detail.png" alt="Mobile item detail"><br><sub><b>Item detail</b></sub></td>
<td width="25%"><img src="docs/screenshots/dark-mobile-03-overview.png" alt="Mobile overview, dark theme"><br><sub><b>Dark theme</b></sub></td>
</tr>
</table>

Navigation collapses to an off-canvas drawer below 768 px and tables become labelled cards on narrow screens. Board drag and drop is pointer-based; on touch devices use the status menu on each card.

### Motion

<img src="docs/screenshots/animation-demo.gif" alt="Short recording of interface transitions" width="720">

<sub>Transitions are 150 to 250 ms and are disabled when the operating system requests reduced motion.</sub>

More images are in [docs/screenshots](docs/screenshots). Captures include only the seeded demo data.

## Feature status

**Implemented** means built, covered by automated tests and exercised in a browser during development. **Partial** means usable with stated gaps. **Deferred** means intentionally not built yet.

### Identity and access

| Feature | Status | Notes |
|---|---|---|
| Registration with email confirmation | Implemented | Confirmation links go to a development mailbox, not a real mail provider |
| Sign in and sign out, cookie sessions | Implemented | ASP.NET Core Identity; server-side session allow-list so sign-out really revokes |
| Password reset, change password, sign out everywhere | Implemented | All of them revoke existing sessions |
| Account lockout and rate limiting | Implemented | Lockout after 5 failures in 15 minutes; limits on auth routes, per-address email throttle and a general API limit |
| Profile | Implemented | |
| Roles: Owner, Admin, Member, Guest | Implemented | Enforced in the service layer on every operation |
| Multi-factor authentication | Deferred | |

### Workspaces and teams

| Feature | Status | Notes |
|---|---|---|
| Workspaces (the tenant and billing unit) | Implemented | A user can belong to several workspaces |
| Members and role changes, leave workspace | Implemented | Last-owner protection |
| Invitations | Implemented | Hashed, single-use, expiring tokens; accept flow |
| Teams | Implemented | Grouping of members inside a workspace |

### Work management

| Feature | Status | Notes |
|---|---|---|
| Projects | Implemented | Short keys, archive (read-only) and delete |
| Work items: task, bug, story | Implemented | Status, priority, assignee, due date; atomically numbered per-project keys such as `WEB-12` |
| Subtasks | Implemented | One level, with roll-up counts |
| Comments | Implemented | Author can edit; author or admin can delete |
| Activity history | Implemented | Append-only per item and per project |
| List and board views | Implemented | Board supports drag and drop plus a menu |
| Search, filters, sorting, paging | Implemented | Text or key search; status, type, priority, assignee filters |
| My work and All work | Implemented | |
| Labels | Not implemented | Planned in the original scope, not built |
| Attachments | Deferred | Excluded from v1 by decision; the design allows adding them later |
| @mentions, export, per-user notification preferences | Deferred | |

### Collaboration and insight

| Feature | Status | Notes |
|---|---|---|
| In-app notifications | Implemented | Assignment, comment and status change; unread badge refreshes every 30 seconds |
| Email or push notifications | Deferred | No production email provider is configured |
| Dashboard (workspace and per project) | Implemented | Counts, breakdowns, workload, deadlines, 14-day trend |

### Billing

| Feature | Status | Notes |
|---|---|---|
| Free, Pro and Business plans with server-side limits | Implemented | Limits enforced on invitations, acceptance, projects and work items (HTTP 402) |
| Stripe Checkout and Customer Portal sessions | Partial | Test mode only. Exercised through fakes and signed fixtures; a full run with real Stripe test keys has not been completed |
| Signed, idempotent webhooks and subscription state machine | Implemented | Verified with automated tests |
| Billing page with usage meters | Implemented | |
| Daily reconciliation, proration and plan-change UI | Deferred | The Stripe portal handles plan changes |
| Live payments | Deferred | Live Stripe keys are refused by the application |

### Platform

| Feature | Status | Notes |
|---|---|---|
| Light and dark themes, responsive layout | Implemented | |
| Docker Compose stack, CI, CodeQL, Dependabot, secret scan | Implemented | Compose is for local use only |
| Demo data | Implemented | Development only |
| Audit log of security actions | Partial | Security events are logged as warnings; there is no user-facing audit log |

## Architecture

WorkNest is a layered modular monolith: one API, one database, one web client. ([ADR 0001](docs/adr/0001-architecture-style.md))

```mermaid
flowchart LR
  User([Team member]) -->|HTTPS| Web["React SPA<br/>served by nginx"]
  Web -->|"/api/v1 (same origin)"| API["ASP.NET Core API"]
  API --> DB[("PostgreSQL")]
  API -->|"Checkout, Portal"| Stripe[("Stripe<br/>test mode")]
  Stripe -->|signed webhooks| API
  API -.->|"not configured"| Mail["Email provider"]
```

The browser only talks to the web origin; nginx forwards `/api` to the API, so cookies are same-origin and CORS is not needed.

### Layers

Dependencies point inward and are enforced by architecture tests.

```mermaid
flowchart BT
  Domain --> Application
  Application --> Infrastructure
  Infrastructure --> Api
```

| Layer | Responsibility |
|---|---|
| `Domain` | Entities, roles and plan rules; no dependencies |
| `Application` | Use-case services, entitlement logic, abstractions for email, billing and persistence |
| `Infrastructure` | EF Core and PostgreSQL, Identity, Stripe gateway, development mailbox |
| `Api` | Minimal API endpoints, authentication, middleware, composition root |

### Data model

```mermaid
erDiagram
  WORKSPACE ||--o{ MEMBERSHIP : has
  USER ||--o{ MEMBERSHIP : joins
  WORKSPACE ||--o{ INVITATION : issues
  WORKSPACE ||--o{ TEAM : has
  TEAM ||--o{ TEAM_MEMBER : includes
  WORKSPACE ||--o{ PROJECT : owns
  PROJECT ||--o{ WORK_ITEM : contains
  WORK_ITEM ||--o{ WORK_ITEM : subtasks
  WORK_ITEM ||--o{ COMMENT : has
  WORK_ITEM ||--o{ ACTIVITY_ENTRY : records
  WORK_ITEM ||--o{ NOTIFICATION : triggers
  WORKSPACE ||--o| SUBSCRIPTION : billed_by
  STRIPE_EVENT }o--|| SUBSCRIPTION : updates
```

Every tenant-owned table carries `workspace_id` and uses composite foreign keys, so a row cannot reference a project, parent item or assignee from another workspace. Schema changes are EF Core migrations ([ADR 0004](docs/adr/0004-database-and-migrations.md)).

### Request flow

```mermaid
sequenceDiagram
  participant B as Browser
  participant A as API
  participant F as WorkspaceScopeFilter
  participant S as Application service
  participant D as PostgreSQL
  B->>A: POST /api/v1/workspaces/{id}/projects (cookie + CSRF header)
  A->>A: authenticate, validate antiforgery token
  A->>F: resolve caller membership in {id}
  F-->>B: 404 if not a member
  F->>S: tenant context and role
  S->>S: role check, plan limit check (per-workspace lock)
  S->>D: insert (global query filter on workspace_id)
  D-->>B: 201, or problem details (402 when a plan limit is reached)
```

### Technology choices

| Concern | Choice | Why |
|---|---|---|
| API | ASP.NET Core (.NET 10), minimal APIs | Strong typing, mature security primitives (Identity, antiforgery, rate limiting) |
| Persistence | EF Core, PostgreSQL 17 | Migrations, global query filters for tenancy, composite keys; runs locally and on Supabase PostgreSQL ([guide](docs/supabase-migration.md)) |
| Authentication | Identity cookie sessions ([ADR 0003](docs/adr/0003-authentication.md)) | HttpOnly cookies avoid storing tokens in browser JavaScript and allow real server-side revocation |
| Frontend | React 19, TypeScript, React Router, Vite | Small dependency set; no UI library, a token-based design system ([notes](docs/ui-design-system.md)) |
| Billing | Stripe Checkout and Portal, webhooks | Stripe owns card data; the app stores only identifiers and subscription state |
| Tests | xUnit, Vitest, jsdom | Integration tests run against real PostgreSQL |
| Delivery | Docker, Docker Compose, GitHub Actions, CodeQL, Dependabot, gitleaks | Reproducible builds and automated checks on every pull request |

## Security architecture

The full review, including how each control was verified, is in [docs/security-audit.md](docs/security-audit.md). It is a developer-run audit, not an independent penetration test, and no security certification is claimed.

| Area | Controls |
|---|---|
| Tenant isolation | Workspace membership checked on every workspace route (404 for non-members); EF Core global query filters on `workspace_id`; composite foreign keys; a route sweep test that fails if a route is reachable without a session or reveals a workspace to a non-member |
| Authentication | Identity with PBKDF2-SHA512 (210,000 iterations), 12+ character passwords, email confirmation, lockout, generic responses that avoid user enumeration, hashed single-use tokens |
| Sessions | `wn_session` cookie: HttpOnly, SameSite=Lax, Secure outside Development, 8 hour sliding expiry, security-stamp validation and a server-side allow-list so logout and password changes revoke copied cookies |
| CSRF | Antiforgery token and header required on all state-changing API calls; the Stripe webhook is excluded and protected by signature instead |
| Authorization | Roles Guest < Member < Admin < Owner enforced in the service layer; last-owner protection; mass-assignment ignored |
| Input handling | Length, format and enum validation; control characters rejected; 1 MB request body limit; page sizes clamped; EF Core parameterised queries, no raw SQL; React escaping with no `dangerouslySetInnerHTML` |
| Abuse controls | Rate limits on auth routes and the general API, per-address email throttle, nginx edge limits, security-event logging without tokens |
| Headers | `nosniff`, frame deny, no-referrer, no-store, API CSP, SPA CSP, Permissions-Policy, COOP/CORP, HSTS outside Development; no CORS (same-origin only) |
| Billing integrity | HMAC-SHA256 signature verification with constant-time compare and 5 minute tolerance, event persistence, one application per event id, ignoring stale events, live Stripe keys refused |
| Supply chain | `npm audit` and NuGet vulnerability checks in CI, gitleaks over history, CodeQL, Dependabot |
| Production surface | OpenAPI, the development mailbox and the billing simulator exist only in Development |

## Billing (Stripe test mode)

| Plan | Members | Active projects | Work items | Test price |
|---|---|---|---|---|
| Free | 5 | 3 | 500 | $0 |
| Pro | 25 | 50 | Unlimited | $12 per seat per month |
| Business | Unlimited | Unlimited | Unlimited | $24 per seat per month |

Prices are placeholders configured in the application, not live Stripe products. Limits are enforced by an entitlement service on the server, so they cannot be bypassed by calling the API directly. Pending invitations count towards seats, and limit checks are serialized per workspace with a database advisory lock to close a race between simultaneous requests.

A subscription changes state only from a signature-verified webhook, never from a browser redirect:

```mermaid
stateDiagram-v2
  [*] --> none
  none --> incomplete: checkout completed
  incomplete --> active: subscription event active
  active --> past_due: invoice payment failed
  past_due --> active: payment recovered
  active --> canceled: subscription deleted
  past_due --> canceled: subscription deleted
  canceled --> incomplete: new checkout
```

Paid limits apply while `active`, `trialing` or `past_due`; every other state falls back to Free limits. See [ADR 0005](docs/adr/0005-billing-and-entitlements.md).

With no Stripe key configured, billing is off and every workspace runs on the Free plan. In Development the Billing page has a simulator that drives the same webhook handler without Stripe.

## Testing and verification

Counts below come from the final verification pass and the [security audit](docs/security-audit.md).

| Suite | Result |
|---|---|
| Backend: unit, architecture, integration (xUnit, real PostgreSQL) | 107 passed (29 unit, 5 architecture, 73 integration) |
| Frontend (Vitest) | 24 passed; lint and type check clean |
| Live attack battery against a running API | 98 of 103 checks passed; the other 5 were reviewed and are not vulnerabilities (see audit) |
| Production-mode run | Dev mailbox and OpenAPI return 404; cookies `Secure; HttpOnly; SameSite=Lax`; HSTS present |
| Dependency scans | `npm audit`: 0 vulnerabilities; NuGet vulnerability scan: none |
| Secret scan (gitleaks over history) | No leaks |
| CI (build, tests, lint, audits, Docker image builds, secret scan, CodeQL) | Passing on the final pull requests |

Not performed: load or denial-of-service testing, multi-instance testing, browser end-to-end tests, a full Stripe test-mode checkout with real keys, and an independent penetration test.

## Getting started

### Prerequisites

- Docker with Compose (simplest route), or
- .NET SDK 10 (pinned in `backend/global.json`), Node.js 22 with npm, and a PostgreSQL server

### Run with Docker Compose

```bash
cp .env.example .env        # then set POSTGRES_PASSWORD in .env
docker compose up --build
```

- Web: http://localhost:3000 (set `WEB_PORT` in `.env` if the port is taken)
- API health: http://localhost:8080/health/live and `/health/ready`

In Development the app seeds a demo workspace on first start. Sign in as `demo@worknest.test` with password `Demo-Password-123`. The "Acme Demo" workspace has two projects, 14 items, comments, a team and notifications. `alex@worknest.test` and `sam@worknest.test` (Members) and `guest@worknest.test` (Guest) use the same password. These accounts exist only when `ASPNETCORE_ENVIRONMENT=Development`.

Confirmation, invitation and reset emails are stored in a development mailbox. Open `/dev/mailbox` in the web app, or call `GET /api/v1/dev/mailbox?to=<address>`, to read the links.

### Run without containers

```bash
# Database only
docker compose up db -d

# Backend, from backend/src/WorkNest.Api (migrations and demo data run on first start)
export ConnectionStrings__Default="Host=localhost;Port=5432;Database=worknest;Username=worknest;Password=<your .env password>"
dotnet run --urls http://localhost:8080

# Frontend, from frontend/
npm ci
npm run dev                                     # http://localhost:3000
npm run dev -- --port 5180 --strictPort         # if 3000 is taken; also set App__PublicBaseUrl=http://localhost:5180 for the API
```

The Vite dev server proxies `/api` to http://localhost:8080 (override with `VITE_DEV_API_TARGET`).

### Run the tests

Backend integration tests create and drop their own throwaway databases, so the PostgreSQL user must be allowed to create databases:

```bash
export WN_TEST_DB="Host=localhost;Port=5432;Username=worknest;Password=<your .env password>"
cd backend && dotnet test WorkNest.slnx

cd frontend && npm run lint && npm run typecheck && npm test && npm run build
```

## Configuration

All environment-specific values come from environment variables; [.env.example](.env.example) lists them. Secrets are never committed.

| Variable | Purpose |
|---|---|
| `POSTGRES_PASSWORD` (required), `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PORT` | Local database |
| `API_PORT`, `WEB_PORT`, `App__PublicBaseUrl` | Ports and the base URL used in emailed links |
| `ASPNETCORE_ENVIRONMENT` | `Development` enables demo data, the dev mailbox and the billing simulator |
| `Billing__SecretKey` | Stripe test-mode secret key (`sk_test_`); live keys are refused |
| `Billing__WebhookSecret`, `Billing__Prices__Pro`, `Billing__Prices__Business` | Stripe webhook secret and test price ids |
| `AllowedHosts`, `Proxy__TrustForwardedHeaders` | Needed behind a real domain and TLS terminator |

### Trying real Stripe test mode

Create test-mode prices in the Stripe dashboard, set the `Billing__*` variables, and point a webhook at `/api/v1/webhooks/stripe` (or run `stripe listen --forward-to localhost:8080/api/v1/webhooks/stripe`) for `checkout.session.completed`, `customer.subscription.created`, `customer.subscription.updated`, `customer.subscription.deleted` and `invoice.payment_failed`.

## API overview

REST under `/api/v1`, JSON bodies, RFC 9457 problem-details errors. State-changing requests need the session cookie plus the antiforgery token from `GET /auth/csrf`. OpenAPI is exposed only in Development.

| Area | Routes (summary) |
|---|---|
| Auth | `/auth/register`, `/confirm-email`, `/resend-confirmation`, `/login`, `/logout`, `/forgot-password`, `/reset-password`, `/me`, `/change-password`, `/sign-out-everywhere`, `/csrf` |
| Workspaces | `/workspaces`, `/workspaces/{id}`, `/members`, `/invitations`, `/teams`, `/leave` |
| Invitations | `/invitations/preview`, `/invitations/accept` |
| Work | `/workspaces/{id}/projects`, `/projects/{id}/items`, `/items`, `/items/{id}`, `/items/{id}/comments`, activity endpoints |
| Insight | `/workspaces/{id}/dashboard`, `/notifications`, `/notifications/read-all` |
| Billing | `/workspaces/{id}/billing`, `/checkout`, `/portal`, and `POST /webhooks/stripe` (signature-verified) |
| Operations | `/health/live`, `/health/ready` |

## Repository layout

| Path | Contents |
|---|---|
| `backend/` | .NET solution: `WorkNest.Domain`, `Application`, `Infrastructure`, `Api`, and unit, architecture and integration tests |
| `frontend/` | React and TypeScript app with Vitest tests and an nginx config for the container image |
| `docs/` | Product brief, requirements, roadmap, architecture overview, ADRs, security audit, UI notes, Supabase guide, screenshots |
| `.github/` | CI, CodeQL, Dependabot, pull request template |
| `docker-compose.yml` | Local stack: PostgreSQL, API, web |

## Engineering decisions

| Decision | Summary | Record |
|---|---|---|
| Layered modular monolith | One deployable unit, architecture tests guard layer direction | [ADR 0001](docs/adr/0001-architecture-style.md) |
| Shared-schema multi-tenancy | `workspace_id` on every tenant table, global filters and composite keys | [ADR 0002](docs/adr/0002-multi-tenancy.md) |
| Cookie sessions instead of JWTs | HttpOnly cookies and server-side revocation; CSRF defended explicitly | [ADR 0003](docs/adr/0003-authentication.md) |
| PostgreSQL, Supabase-ready | Local Postgres for the prototype, connection-string swap later | [ADR 0004](docs/adr/0004-database-and-migrations.md) |
| Single entitlement service | All plan limits decided in one place on the server | [ADR 0005](docs/adr/0005-billing-and-entitlements.md) |
| Configuration-driven externals | Email, Stripe, domains and hosting are configuration, not code | [ADR 0007](docs/adr/0007-configuration-and-deferred-activities.md) |
| API conventions and testing | Problem-details errors, integration tests on real PostgreSQL | [ADR 0008](docs/adr/0008-api-conventions-and-testing.md) |
| Application layer uses EF Core abstractions | Pragmatic trade-off against repository boilerplate | [ADR 0009](docs/adr/0009-application-layer-and-ef-core.md) |

[ADR 0006](docs/adr/0006-background-processing.md) proposes a transactional outbox with an in-process worker; it has not been implemented.

## Known limitations and remaining production work

This is a prototype. The list below is what stands between it and a public launch.

**Not built**
- Multi-factor authentication and a password breach check
- A production email provider; email flows only run through the development mailbox
- Labels, attachments, @mentions, export, per-user notification preferences
- Email or push notifications; the inbox badge polls every 30 seconds
- A daily Stripe reconciliation job and plan-change UI beyond the Stripe portal
- Legal pages, domain, public deployment and a deployment pipeline

**Verified only partially**
- Stripe test mode: the Stripe client and webhooks are tested through fakes and signed fixtures. A complete checkout with real test keys has not been clicked through.
- Board drag and drop is pointer-based, not touch.

**Security and operations**
- No CAPTCHA, WAF or IP reputation. Rate limits and the email throttle are in memory on a single server and reset on restart.
- Alerting, log shipping, backups and monitoring are not set up.
- `docker-compose.yml` defaults to `Development`, which exposes the unauthenticated development mailbox. Use it only on a local machine; Production mode removes it.
- Production needs a TLS terminator that sends `X-Forwarded-Proto: https`, with `AllowedHosts` and `Proxy__TrustForwardedHeaders` set.
- Untested: load and denial-of-service behaviour, multiple instances, browser end-to-end automation, third-party penetration test.

The recommended sequence before any real deployment is listed at the end of the [security audit](docs/security-audit.md).

## Documentation

- [Product brief](docs/product-brief.md) and [requirements](docs/requirements.md)
- [Roadmap and milestone gates](docs/roadmap.md)
- [Architecture overview](docs/architecture/overview.md) and [ADRs](docs/adr)
- [Security audit](docs/security-audit.md) and [security policy](SECURITY.md)
- [UI design system notes](docs/ui-design-system.md)
- [Moving to Supabase PostgreSQL](docs/supabase-migration.md)

## License

MIT, see [LICENSE](LICENSE).
