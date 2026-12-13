# ADR 0007: Configuration-driven external dependencies

Status: Proposed (confirmed at Milestone 0 review) · Date: 2026-12-13

## Context
Legal entity, live Stripe, domain, public deployment and email provider are decided later and must not require code changes.

## Decision
- All environment-specific values (URLs, CORS origins, cookie settings, Stripe keys and price IDs, email provider, storage provider) come from configuration bound to validated options classes; the application fails fast at startup if required values are missing.
- External services sit behind interfaces with local implementations for development (console email sink, local file storage placeholder for future attachments).
- Secrets come from environment variables or a secret store, never from the repository. `.env` is git-ignored; `.env.example` lists variables with placeholder values.

## Consequences
- Moving to production is configuration and deployment work.
- Startup validation prevents partially configured deployments.
