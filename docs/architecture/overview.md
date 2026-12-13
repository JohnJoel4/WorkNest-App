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

## Data model (planned, Gate 1 to Gate 3)

```mermaid
erDiagram
  WORKSPACE ||--o{ MEMBERSHIP : has
  USER ||--o{ MEMBERSHIP : joins
  WORKSPACE ||--o{ PROJECT : owns
  PROJECT ||--o{ WORK_ITEM : contains
  WORK_ITEM ||--o{ COMMENT : has
  WORKSPACE ||--|| SUBSCRIPTION : billed_by
  SUBSCRIPTION ||--o{ STRIPE_EVENT : updated_by
  WORKSPACE ||--o{ AUDIT_EVENT : records
```

Every tenant-owned table carries `workspace_id` and is filtered by it (ADR 0002).

## Subscription state machine (planned, Gate 3)

```mermaid
stateDiagram-v2
  [*] --> free
  free --> incomplete: checkout started
  incomplete --> active: webhook confirms payment
  incomplete --> free: checkout expired
  active --> past_due: invoice payment failed
  past_due --> active: payment recovered
  past_due --> canceled: retries exhausted
  active --> canceled: canceled at period end
  canceled --> free: period ended
```

State changes are applied only from verified Stripe webhooks (ADR 0005).

## Deployment shape

Local: Docker Compose runs `db`, `api` and `web`. Production: the same two container images run on any US container host against managed PostgreSQL (Supabase). No deployment targets are configured in this repository yet.
