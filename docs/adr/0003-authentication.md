# ADR 0003: Authentication with ASP.NET Core Identity cookie sessions

Status: Accepted (owner approved 2026-12-13; supersedes the earlier JWT-plus-refresh-token proposal) · Date: 2026-12-13

## Context
Need email and password, MFA (later), sessions, password reset, and no vendor lock-in so the database can move between local PostgreSQL and Supabase. The earlier proposal (short-lived JWT access tokens plus rotating refresh tokens) added moving parts without benefit for a same-origin browser app.

## Decision
- ASP.NET Core Identity for users, password hashing, lockout, email confirmation, password reset and (later) TOTP MFA.
- **Cookie-based sessions** issued by ASP.NET Core authentication: httpOnly, `Secure` (always outside local development), `SameSite=Lax`, a host-only cookie with a `__Host-` prefix where the deployment allows it, sliding expiration with an absolute maximum lifetime.
- Server-side session validation through the Identity security stamp, so password change, role change, removal from a workspace and "sign out everywhere" take effect on the next request.
- **CSRF protection:** ASP.NET Core antiforgery. The API issues a request token on sign-in and session refresh; the SPA sends it in a custom header on every state-changing request. Cookies use `SameSite=Lax`, which also covers cross-site form posts, and state-changing endpoints never accept GET.
- Frontend and API share one origin through the reverse proxy, so CORS is not enabled by default.
- Authentication endpoints are rate limited, return generic errors (no user enumeration), and lock out after repeated failures.
- Authorization is policy-based and re-evaluated against workspace membership and entitlements on each request (ADR 0002, 0005).

## Consequences
- Fewer moving parts than token pairs; immediate revocation; no tokens in browser-accessible storage.
- Not suited to third-party API clients. API tokens and SSO (OIDC/SAML) are added later as additional authentication schemes on the same user model.
- Requires same-site deployment of web and API (the default Compose setup).
- Rejected: Supabase Auth (couples identity to one vendor); JWTs in browser storage (XSS exposure); JWT-in-cookie plus refresh rotation (complexity without need).
