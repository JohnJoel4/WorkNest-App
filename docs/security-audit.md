# Security audit — M8

Scope: the WorkNest API, Identity/session handling, the nginx edge, the SPA and the container/CI configuration, at the head of `claude/m8-finalize-audit`. Method: code review, a live attack battery (103 checks) against a running API, 107 backend and 24 frontend automated tests, dependency and secret scans, and a Production-mode run. This is a prototype audit by the project's developer tooling, not an independent penetration test. It does not show that the app is safe from every attacker or bot.

## Summary

| Severity | Found | Fixed in M8 | Open |
|---|---|---|---|
| Critical | 0 | 0 | 0 |
| High | 0 | 0 | 0 |
| Medium | 9 | 8 | 1 (deployment default) |
| Low | 6 | 3 | 3 (accepted) |

## Findings

| # | Sev | Finding | Status |
|---|---|---|---|
| 1 | Medium | Logout did not revoke a copied session cookie (replay returned 200). | Fixed: server-side session allow-list; logout, change-password, reset and sign-out-everywhere revoke. Tested. |
| 2 | Medium | Unknown enum values (role, item type) returned 500. | Fixed: mapped to 400. Tested. |
| 3 | Medium | NUL byte in text returned 500 (Postgres rejects 0x00). | Fixed: control characters rejected at validation; DB error mapped to 400. Tested. |
| 4 | Medium | No global request-body limit (8 MB body reached field validation). | Fixed: 1 MB Kestrel limit, 413 on larger bodies, nginx `client_max_body_size 1m`. Tested at API and nginx. |
| 5 | Medium | No per-address email throttle; 15 forgot-password calls sent 15 emails. | Fixed: 3 per 15 min per address and action; response unchanged (202). Tested. |
| 6 | Medium | Only auth endpoints were rate limited; no general API limit. | Fixed: 600/min per user (per IP when anonymous), configurable. Tested. |
| 7 | Medium | Behind nginx every client shared the proxy IP, so one rate-limit bucket. | Fixed: opt-in forwarded-header trust (`Proxy:TrustForwardedHeaders`, one hop); nginx overwrites `X-Forwarded-For`. Spoofed header does not bypass the limit. Tested. |
| 8 | Medium | Missing HSTS, Permissions-Policy, API CSP, COOP/CORP; `Server` banner exposed. | Fixed in API and nginx. Tested. |
| 9 | Medium | `docker-compose.yml` defaults to `Development`, which exposes the unauthenticated dev mailbox (holds confirmation and reset links). | **Open.** Kept for local convenience. Must not be used for any shared or public deployment; Production mode verified to remove it. |
| 10 | Low | Password hash iterations at framework default. | Fixed: PBKDF2-SHA512, 210,000 iterations (OWASP). Existing hashes upgrade on next login. |
| 11 | Low | No security-event logging. | Fixed: warnings for 401/403/429/413 and rejected CSRF (path only, never query strings or tokens). |
| 12 | Low | EF Core logged SQL at Information. | Fixed: Warning. |
| 13 | Low | `style-src 'unsafe-inline'` in the SPA CSP (React inline styles). | Accepted. Scripts remain `'self'` only. |
| 14 | Low | `AllowedHosts: "*"`. | Accepted; emailed links use the configured `PublicBaseUrl`, not the Host header. Restrict at deployment. |
| 15 | Low | Compose also publishes the API on 127.0.0.1:8080, bypassing nginx. | Accepted (loopback only). With forwarded-header trust on, a local caller could spoof an address. |

## Protections: implemented and how they were verified

| Area | Implemented | Verified by |
|---|---|---|
| Authentication | Identity cookie sessions, 12+ char password policy, email confirmation, lockout (5 failures / 15 min), generic login/register/forgot responses, hashed invitation tokens, 2 h single-use tokens | Integration tests; live: lockout, guessed tokens rejected, no user enumeration (response bodies and timing), reset revokes sessions |
| Sessions and cookies | `wn_session` HttpOnly, SameSite=Lax, Secure outside Development, 8 h sliding, security-stamp check every request, server-side revocation | Tests; Production-mode run confirmed `secure; httponly; samesite=lax` and HSTS |
| CSRF | Antiforgery token + header on all non-safe `/api` methods (Stripe webhook excluded, signature-verified instead) | Live: missing, forged, other-session and cross-site form requests rejected |
| Authorization and tenancy | Per-workspace membership (404 for non-members), EF global tenant filters, role checks in services (Guest < Member < Admin < Owner), last-owner protection, mass assignment ignored | Live: 15+ cross-tenant routes, role matrix, search isolation, cross-tenant assignee/parent rejected; architecture tests |
| Injection | EF Core parameterised queries; no raw SQL; React escaping, no `dangerouslySetInnerHTML` | Live: SQL payloads in every list parameter (no 5xx, no timing delay, tables intact); stored XSS returned as inert JSON with `nosniff`; CRLF payloads |
| Input validation | Length, format and enum validation; control characters rejected; pageSize clamped; 1 MB body limit | Live and integration tests |
| Rate limiting / brute force | Auth endpoints 30/min per IP (app) plus nginx edge limit; general API 600/min; email throttle; lockout | Integration tests; nginx run live (429 after burst, `/auth/csrf` unaffected) |
| Headers, CORS, CSP | nosniff, frame deny, no-referrer, no-store, API CSP `default-src 'none'`, SPA CSP, Permissions-Policy, COOP/CORP, HSTS (non-Development); no CORS (same-origin only) | Live header checks on API and nginx; foreign-origin request gets no CORS headers |
| Secrets | No secrets in repo; Stripe test keys only; webhook secret required (503 if unset), HMAC-SHA256, constant-time compare, 5 min tolerance | gitleaks over full history: clean; forged/unsigned webhooks rejected |
| Errors and logging | Problem-details responses, no stack traces; security events logged without tokens | Live checks |
| Dependencies | `npm audit`: 0 vulnerabilities; `dotnet list package --vulnerable --include-transitive`: none | Run this audit |
| Production surface | OpenAPI, dev mailbox and billing simulator exist only in Development | Production run: all return 404 |

## Missing or limited protections

- **No CAPTCHA or bot scoring.** Defenses against automated abuse are rate limits, lockout, email throttling and logging only. Recommend Cloudflare Turnstile or hCaptcha on register and forgot-password before any public exposure (external service; needs authorization).
- **Throttles are in memory and per instance.** The API limiter and email throttle reset on restart and do not share state across replicas. Use a shared store (Redis) or a WAF before running more than one instance.
- **No WAF, no IP reputation, no alerting.** Suspicious activity is logged at Warning but nothing watches the logs.
- **No production email provider** (ADR 0007 pending), so email flows are exercised only through the dev mailbox.
- **No MFA, no password-breach check** (e.g. HIBP). Recommended before launch.
- **Production requires a TLS terminator** that sends `X-Forwarded-Proto: https` with `Proxy:TrustForwardedHeaders=true`. Without it the CSRF endpoint returns 500 because cookies are Secure; this fails closed.
- **Not tested:** real Stripe live-mode flow, load/denial-of-service behaviour, multi-instance behaviour, browser-based XSS fuzzing, third-party penetration test.

## Tests performed

| Test | Result |
|---|---|
| Live attack battery, before fixes | 87 / 103 passed; 16 flagged: 8 real findings (1-8), the rest test-script errors |
| Live attack battery, after fixes | 98 / 103 passed. The 5 remainder are verified non-issues: login 401 bodies identical apart from `traceId`; re-parenting via PATCH is ignored (parent stays null); cross-workspace project activity returns an empty list, not data; Secure cookie and HSTS are off only in Development and confirmed on in the Production run |
| Backend tests (unit, architecture, integration) | 107 passed (29 + 5 + 73), including 9 new hardening tests |
| Frontend (Vitest, oxlint, tsc, build) | 24 tests passed; lint and type check clean |
| nginx edge (real instance) | Auth-route 429 after burst, non-auth route unlimited, 2 MB body 413, headers present |
| Production-mode API run | Dev mailbox and OpenAPI 404; cookies `Secure; HttpOnly; SameSite=Lax`; HSTS present |
| gitleaks (21 commits) | No leaks |
| `npm audit` / NuGet vulnerability scan | 0 / none |

## Recommended before any real deployment

1. Run only in `Production` mode behind TLS; set `AllowedHosts`, `PublicBaseUrl` and Stripe secrets via environment, not files.
2. Add Turnstile/hCaptcha, MFA and a shared rate-limit store.
3. Choose and configure a transactional email provider; remove reliance on the dev mailbox.
4. Add log shipping and alerts on the security-event warnings.
5. Commission an independent penetration test.
