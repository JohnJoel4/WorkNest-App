# Architecture Overview

Status: Milestone 0. Diagrams marked *planned* describe designs implemented in later milestones.

## System context

```mermaid
flowchart LR
  User([Team member / admin]) -->|HTTPS| Web[React SPA<br/>served by nginx]
  Web -->|/api/v1| API[ASP.NET Core API]
  API --> DB[(PostgreSQL)]
  API -->|Checkout, Portal, webhooks| Stripe[(Stripe - test mode)]
  Stripe -->|signed webhooks| API
  API -.->|later| Mail[Email provider]
```

The browser only talks to the web origin. The reverse proxy forwards `/api` to the API, so cookies are same-origin and CORS is not needed in the default setup.

## Layers (enforced by architecture tests)

```mermaid
flowchart BT
  Domain --> Application
  Application --> Infrastructure
  Infrastructure --> Api
```

| Layer | Responsibility | May depend on |
|---|---|---|
| Domain | Entities, value objects, domain rules | nothing |
| Application | Use cases, interfaces (persistence, billing, email), entitlement logic | Domain |
| Infrastructure | EF Core, PostgreSQL, Stripe, email, background worker | Application |
| Api | HTTP endpoints, auth, middleware, composition root | Application, Infrastructure |

## Data model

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

Every tenant-owned table carries `workspace_id`, is filtered by it and uses composite foreign keys so rows cannot reference another workspace (ADR 0002). `SUBSCRIPTION` and `STRIPE_EVENT` are the exception: webhooks have no user context, so they are never exposed through tenant-filtered queries and are always read by explicit workspace id.

## Request flow

```mermaid
sequenceDiagram
  participant B as Browser
  participant A as API
  participant F as WorkspaceScopeFilter
  participant S as Application service
  participant D as PostgreSQL
  B->>A: POST /api/v1/workspaces/{id}/projects (cookie + CSRF header)
  A->>A: authenticate, check antiforgery token
  A->>F: resolve membership of caller in {id}
  F-->>B: 404 if not a member
  F->>S: tenant context and role set
  S->>S: role check, plan limit check (per-workspace lock)
  S->>D: insert (global query filter and write guard on workspace_id)
  D-->>B: 201 or RFC 9457 problem (402 when a plan limit is reached)
```

## Subscription state machine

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

Paid limits apply in `active`, `trialing` and `past_due`; every other state falls back to Free limits. State changes are applied only from signature-verified webhooks, once per event id and never from an older event (ADR 0005).

## Deployment shape

Local: Docker Compose runs `db`, `api` and `web`. Production: the same two container images run on any US container host against managed PostgreSQL (Supabase). No deployment targets are configured in this repository yet.
