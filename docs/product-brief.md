# WorkNest Product Brief

Version 1.1 (draft for approval) · 2026-12-13
**[ASSUMPTION]** marks anything not yet confirmed by the product owner.

## 1. Vision

WorkNest is a commercial project and work management SaaS that helps teams plan, track and
deliver work in one place, with the security and reliability business customers expect and
without the configuration sprawl of enterprise tools.

Positioning: *Projects and tasks your team will keep up to date, on a platform your security reviewer will approve.*

Differentiators:
1. **Trust by default.** Audit log, full data export and MFA on paid plans from the start.
2. **Opinionated simplicity.** A focused core (projects, tasks, board, list) instead of unlimited customization.
3. **Data ownership.** Full export at any time; documented retention and deletion.

## 2. Target customers (decided)

- Small and medium-sized businesses.
- Software development teams.
- Project-based organizations (agencies, consultancies, professional services).

Implication: the core must serve general business teams first. Developer-specific features
(sprints, GitHub integration, issue keys) are Phase 2 **[ASSUMPTION]**.

## 3. Personas

| Persona | Goal | What WorkNest must do |
|---|---|---|
| **Org Owner / Admin** (ops, IT, founder) | Control access, spend, compliance | Members, roles, subscription management, audit log, export |
| **Project Manager** | Deliver on time | Projects, assignment, due dates, board |
| **Team Member / Developer** | Know what to do next | "My work" view, fast updates, low-noise notifications |
| **Guest / Client** | See progress, give feedback | Access limited to shared projects |

## 4. Business model (decided)

Commercial SaaS, per-seat subscription billed through Stripe. Billing is a launch blocker: it must be
fully implemented and tested before public launch. Stripe stays in test mode until launch readiness is signed off.

| Plan | Audience | Limits (all **[ASSUMPTION]**, tune before launch) | Price |
|---|---|---|---|
| **Free** | Evaluation, very small teams | 1 workspace, up to 5 members, 3 active projects, 90-day activity history | $0 |
| **Pro** | Growing teams | Up to 50 members, unlimited projects, full history, audit log (30 days), data export | TBD per seat/month |
| **Business** | Larger or security-sensitive teams | Unlimited members, audit log (1 year), enforced MFA, priority support; SSO in Phase 2 | TBD per seat/month |

Prices are intentionally unset: competitor pricing was not verified and must be checked at decision time.

## 5. Competitive landscape

| Product | Strength | Gap WorkNest targets |
|---|---|---|
| Asana, monday.com | Polish, breadth | Security/admin features gated to higher tiers; cost growth per seat |
| ClickUp | Breadth, price | Complexity |
| Jira | Engineering depth | Heavy for non-engineering teams; admin overhead |
| Linear | Speed, design | Engineering-only |
| Trello | Simplicity | Outgrown quickly; limited admin and reporting |
| Smartsheet, Wrike | Enterprise PM | Cost, dated UX |

Qualitative only; pricing and feature details were not verified.

## 6. Delivery stages and scope

| Stage | Description | Target |
|---|---|---|
| **Prototype** | Complete, functional product in the private repository; Stripe in test mode; runs locally via Docker; no public deployment | Mon 2026-12-14, 06:00 Central (scope tiers in `roadmap.md`) |
| **Production preparation** | Hardening, deployment, legal, tax, live Stripe, domain, operations | After prototype, owner-scheduled |
| **Commercial launch** | Customer onboarding | Owner decision |

Deferred external activities (not engineering work, must not require major code changes later): legal entity registration, live Stripe activation and production credentials, domain registration, public deployment, customer onboarding. The application treats WorkNest as a commercial SaaS from day one: all of these are configuration (environment variables, provider interfaces, per-environment secrets), not code.

### Product scope (Release 1 definition)
**Product**
- Sign-up, email verification, login, password reset, TOTP MFA.
- Workspaces with invitations and roles (Owner, Admin, Member, Guest); project-level roles.
- Projects (create, archive); work items with types (task, bug, story) and project-scoped keys (e.g. WN-123), covering both task and issue management (title, sanitized rich-text description, assignee, status, priority, due date, labels, one level of subtasks, comments, @mentions).
- Views: list, Kanban board, "My work"; workspace dashboard (open work by status, overdue, assigned to me, recent activity).
- Notifications (in-app and email), workspace search.
- Audit log, workspace data export, soft delete with 30-day restore.

**Billing (launch-blocking)**
- Free, Pro and Business plans via Stripe Checkout and Customer Portal.
- Lifecycle: checkout, renewal, cancellation, upgrade, downgrade, proration, invoices, payment-failure handling, webhooks.
- Backend enforcement of plan permissions and limits (entitlements).
- Billing screen: plan, seats, next invoice, invoice history, payment method (Stripe-hosted pages).

**Platform**
- US-hosted production environment, backups and tested restore, monitoring and alerting, CI/CD, legal pages (Terms, Privacy, DPA).

### Excluded from Release 1 (design for later)
- **File attachments.** Architecture must allow them later: a storage abstraction, an attachment extension point on tasks, and size/plan-limit hooks in the entitlements model.
- Timeline/Gantt, dependencies, custom fields, templates, automations.
- SSO/SCIM, public API and webhooks, Slack/GitHub integrations, sprints.
- Mobile apps, AI features, EU data residency, SOC 2 certification, multi-currency.

## 7. Success metrics **[ASSUMPTION]**
- Activation: workspace creates a project and invites a teammate within 7 days ≥ 40%.
- Free-to-paid conversion within 90 days ≥ 3%.
- Availability 99.9%; zero data-loss incidents; payment-failure recovery rate tracked.

## 8. Constraints
- One primary developer supported by AI engineering tools.
- Data residency: United States.
- Fixed stack: React, ASP.NET Core, EF Core, Supabase Postgres, Docker, GitHub Actions, Stripe.
- Monday 2026-12-14, 06:00 Central is a private prototype deadline, not a public launch. About 36 hours remain at time of writing. See `roadmap.md` for what is realistic.

## 9. Open decisions (owner input needed)
1. Prices and seat model for Pro and Business (per seat, or tiers with included seats).
2. Plan limits above.
3. (Deferred) Legal entity, live Stripe account owner, domain, email domain.
4. Free plan without credit card (recommended) and whether paid plans include a trial.
5. Approve the tiered Monday scope and milestone gates in `roadmap.md`.
6. Provide Stripe test-mode keys and a Supabase project (or approve local Postgres only for the prototype).
