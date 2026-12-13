# ADR 0001: Layered modular monolith

Status: Proposed (confirmed at Milestone 0 review) · Date: 2026-12-13

## Context
One developer, a prototype due in days, and a commercial product to follow. Needs strong boundaries without operational overhead.

## Decision
A single deployable ASP.NET Core application organized in layers: Domain, Application, Infrastructure, Api. Dependencies point inward only (Domain ← Application ← Infrastructure ← Api). Enforced by architecture tests. The React app is a separate static frontend served behind the same origin.

## Consequences
- Simple to build, test and deploy; one database transaction boundary.
- Boundaries are enforced in code, so modules can be extracted later if scale demands.
- Rejected: microservices (operational cost, no benefit at this scale).
