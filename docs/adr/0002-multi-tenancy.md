# ADR 0002: Shared-schema multi-tenancy

Status: Proposed (confirmed at Milestone 0 review) · Date: 2026-12-13

## Context
Workspaces are the tenant and billing unit. Cross-tenant leakage is the highest-severity risk.

## Decision
One database, one schema. Every tenant-owned table carries `workspace_id`. EF Core global query filters scope every query to the current workspace, resolved from the authenticated principal. Composite foreign keys include `workspace_id` where practical so cross-tenant references are impossible at the database level. Automated tests attempt cross-tenant access for every resource. PostgreSQL row-level security may be added later as defense in depth.

## Consequences
- Cheap to operate and migrate; one migration applies to all tenants.
- Correctness depends on filters and tests; any query bypassing filters must be explicit and reviewed.
- Rejected: schema-per-tenant or database-per-tenant (operational cost at this stage). Data residency is a deployment property (US region), not a tenant property.
