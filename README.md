# WorkNest

A project and work management platform for teams: projects, tasks and issues, collaboration, and subscription billing.

**Status:** private prototype in development. See [docs/roadmap.md](docs/roadmap.md) for scope, milestones and acceptance criteria.

## Repository layout

| Path | Contents |
|---|---|
| `backend/` | ASP.NET Core (.NET 10) API: `WorkNest.Domain`, `Application`, `Infrastructure`, `Api`, plus unit, architecture and integration tests |
| `frontend/` | React + TypeScript (Vite) app with Vitest |
| `docs/` | Product brief, requirements, roadmap, architecture, ADRs, migration guide |
| `.github/` | CI workflows, CodeQL, Dependabot, PR template |
| `docker-compose.yml` | Local stack: PostgreSQL, API, web |

## Prerequisites
- .NET SDK 10 (pinned in `backend/global.json`)
- Node.js 22 and npm
- Docker with Compose (for the local stack and PostgreSQL)

## Quick start (Docker Compose)
```bash
cp .env.example .env        # then edit .env and set POSTGRES_PASSWORD
docker compose up --build
```
- Web: http://localhost:3000
- API health: http://localhost:8080/health/live and `/health/ready`

## Development without containers
```bash
# Database only
docker compose up db

# Backend (from backend/)
export ConnectionStrings__Default="Host=localhost;Port=5432;Database=worknest;Username=worknest;Password=<your .env password>"
dotnet run --project src/WorkNest.Api

# Frontend (from frontend/)
npm ci
npm run dev
```

In Development the API stores outgoing email (confirmation, password reset, invitations) in a local mailbox instead of sending it. Open http://localhost:3000/dev/mailbox, or `GET /api/v1/dev/mailbox?to=<address>`, to read the links. That route does not exist outside Development.

## Tests and checks
Backend integration tests run against a real PostgreSQL server and create and drop their own throwaway databases. Point `WN_TEST_DB` at a server whose user may create databases (the compose `db` service works):
```bash
export WN_TEST_DB="Host=localhost;Port=5432;Username=worknest;Password=<your .env password>"
cd backend && dotnet test WorkNest.slnx
cd frontend && npm run lint && npm run typecheck && npm test && npm run build
```
CI runs the same checks plus dependency vulnerability audits, a secret scan and Docker image builds.

## Configuration
All environment-specific values come from environment variables; see [.env.example](.env.example). Secrets are never committed. Stripe, email, domains and hosting are configuration only, so they can be added later without code changes ([ADR 0007](docs/adr/0007-configuration-and-deferred-activities.md)).

## Documentation
- [Product brief](docs/product-brief.md)
- [Requirements](docs/requirements.md)
- [Roadmap and milestone gates](docs/roadmap.md)
- [Architecture overview](docs/architecture/overview.md)
- [Architecture decision records](docs/adr)
- [Moving to Supabase PostgreSQL](docs/supabase-migration.md)
- [Security policy](SECURITY.md)

## License
Not yet chosen. This is a private repository; all rights reserved by the owner.
