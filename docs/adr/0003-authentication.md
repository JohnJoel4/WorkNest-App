# ADR 0003: Authentication with ASP.NET Core Identity

Status: Proposed (confirmed at Milestone 0 review) · Date: 2026-12-13

## Context
Need email and password, MFA (later), sessions, password reset, and no vendor lock-in so the database can move between local PostgreSQL and Supabase.

## Decision
ASP.NET Core Identity for user storage, password hashing and MFA. Short-lived access token (15 minutes) plus rotating refresh token, both in httpOnly, SameSite=Strict, Secure cookies. Refresh tokens are stored hashed with reuse detection. Frontend and API share one origin through the reverse proxy; state-changing requests also require a custom header as CSRF defense. Detailed design is reviewed at Gate 1.

## Consequences
- Full control, portable across hosts, no dependency on Supabase Auth.
- More code to own and test than a hosted provider.
- SSO (OIDC/SAML) is added later as an additional sign-in method on the same user model.
- Rejected: Supabase Auth (couples identity to one vendor); tokens in browser storage (XSS exposure).
