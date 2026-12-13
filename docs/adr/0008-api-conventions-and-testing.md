# ADR 0008: API conventions and testing strategy

Status: Proposed (confirmed at Milestone 0 review) · Date: 2026-12-13

## Context
Consistent APIs and a test pyramid keep a one-person team fast and safe.

## Decision
- REST over HTTPS under `/api/v1`; JSON; RFC 9457 problem details for errors; OpenAPI generated from code; cursor pagination with a maximum page size; optimistic concurrency via row version.
- Authorization is declarative per endpoint and re-checked in the application layer against workspace membership and entitlements.
- Tests: xUnit unit tests for domain and application logic; architecture tests for layering; integration tests against real PostgreSQL (Testcontainers locally and in CI) for persistence, authorization and tenant isolation; Vitest and Testing Library for the frontend; browser end-to-end tests are added after the prototype.
- CI blocks merges on build, tests, lint, dependency audit and secret scan.
