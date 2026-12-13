# Moving from local PostgreSQL to Supabase PostgreSQL

The application uses standard PostgreSQL and EF Core migrations only (ADR 0004), so no code changes are required. This guide documents the procedure; it has not yet been run against a Supabase project.

## Prerequisites
- A Supabase project created in a US region.
- A plan that provides point-in-time recovery if the 5-minute RPO target is required (verify current plan features in the Supabase dashboard).
- The project's database password, kept in a secret store (never in the repository).

## Steps
1. **Create a dedicated application role** (not the `postgres` superuser) with rights on the application schema only. Create a separate migration role if migrations run under different privileges.
2. **Choose connection types.**
   - Migrations: use the *direct connection* (or session-mode pooler). Do not run migrations through the transaction-mode pooler.
   - Application: the transaction-mode pooler is acceptable. Add the Npgsql options required for pooled operation (disable server-side prepared statement reuse as needed) in the connection string.
3. **Set configuration** in the target environment: `ConnectionStrings__Default=Host=...;Port=...;Database=postgres;Username=...;Password=...;SSL Mode=Require`.
4. **Apply migrations** with the EF Core tool against the direct connection, from a trusted machine or the deployment pipeline: `dotnet ef database update --project backend/src/WorkNest.Infrastructure --startup-project backend/src/WorkNest.Api`.
5. **Lock down the Supabase data API.** The .NET API is the only data path. Disable the auto-generated REST/GraphQL exposure for application tables, or enable row-level security with no permissive policies for the `anon` and `authenticated` roles.
6. **Verify:** health endpoint `/health/ready` is healthy; run the integration smoke checks; confirm backups and point-in-time recovery are enabled.
7. **Restore drill:** restore a backup into a scratch project and confirm the application starts against it before treating the environment as production-ready.

## Data transfer from a local database
Use `pg_dump --no-owner --no-privileges` and restore to Supabase with `psql`, or re-seed through the application. Prototype data is not expected to be migrated.

## Rollback
Keep the previous connection string. Migrations are forward-only and backward compatible (expand, migrate, contract), so the previous application version keeps working against the migrated schema.
