# ADR 0009: Application layer may use EF Core abstractions

Status: Accepted · 2026-12-13

## Context
ADR 0001 kept the Application layer free of persistence. In practice a repository abstraction over EF Core adds ceremony and hides query shape, tenant filters and projections without adding testability that integration tests on real PostgreSQL do not already provide.

## Decision
Application services depend on `IAppDbContext` (EF Core `DbSet` types) declared in the Application layer and implemented by Infrastructure. Application still must not reference ASP.NET Core, Npgsql or EF Core Relational. The architecture tests enforce this. Domain stays free of all frameworks.

## Consequences
- Fewer layers and simpler queries; tenant filters apply automatically through the context.
- Business rules are tested end to end against PostgreSQL (one throwaway database per test class, `WN_TEST_DB`).
- Swapping the ORM would touch Application; accepted for a single-database product.
