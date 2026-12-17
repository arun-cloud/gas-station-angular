# Forecourt: gas station management

Multi-branch gas station operations for Saudi Arabia: branches, pumps and tanks, sales, shifts, reconciliation,
inventory, purchasing, reports and ZATCA e-invoicing (phase 1 and phase 2 Fatoora reporting and clearance). Arabic and English, right-to-left by default.

| Part | Stack |
|------|-------|
| `api/` | ASP.NET Core Web API (.NET 10 LTS), EF Core 10, SQL Server, ASP.NET Identity + JWT |
| `web/` | Angular 22 (standalone components, signals), SCSS, no UI kit |
| Ops | Docker Compose (SQL Server, API, nginx serving the web app) |

The functional reference is the earlier Next.js app (`arun-cloud/gas-station-master`). Loyverse is out of scope.

## Run it with Docker

```bash
cp .env.example .env        # then edit the values
docker compose up --build
```

Open http://localhost:8080 and sign in with `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD`.
The API applies migrations and seeds the company, a `MAIN` branch and the system lists on start.
In Production the API refuses to start with a short or example `JWT_KEY` or an empty connection string.
Deploying, backups, key rotation and health checks: [docs/OPERATIONS.md](docs/OPERATIONS.md).
ZATCA phase 2 setup and onboarding: [docs/ZATCA-PHASE-2.md](docs/ZATCA-PHASE-2.md).

## Run it for development

Requirements: .NET 10 SDK, Node 22+, and SQL Server (local install or `docker compose up db`).

```bash
# API (http://localhost:5277)
cd api
dotnet tool restore
export ConnectionStrings__Default="Server=localhost,1433;Database=GasStation;User Id=sa;Password=<pwd>;TrustServerCertificate=True"
export Jwt__Key="<at least 32 random characters>"
export Seed__AdminEmail=admin@example.com Seed__AdminPassword=ChangeMe123
dotnet run --project src/GasStation.Api --launch-profile http

# Web (http://localhost:4200, proxies /api to the API)
cd web
npm install
npm start
```

No SQL Server at hand? Add `Database__Provider=Sqlite` and `ConnectionStrings__Default="Data Source=demo.db"` to run the
API on a throwaway SQLite file. That mode is for demos only; production uses SQL Server and migrations.

## Database migrations

```bash
cd api
dotnet ef migrations add <Name> -p src/GasStation.Infrastructure -o Persistence/Migrations
dotnet ef database update -p src/GasStation.Infrastructure   # uses ConnectionStrings__Default
dotnet ef migrations script --idempotent -p src/GasStation.Infrastructure -o migrate.sql   # for DBAs
```

## Tests

```bash
cd api && dotnet test          # API integration tests (in-memory SQLite, no SQL Server needed)
cd web && npx ng test --watch=false
cd web && npx ng build         # strict TypeScript + template type checking
```

## Project layout

```
api/
  src/GasStation.Domain          entities and enums, no dependencies
  src/GasStation.Application     use cases: services, DTOs, FluentValidation validators
  src/GasStation.Infrastructure  EF Core DbContext, migrations, Identity, JWT, seeding
  src/GasStation.Api             controllers, auth policies, error handling, Program.cs
  tests/GasStation.Tests         integration tests through the real HTTP pipeline
web/src/app/
  core/       API client, auth, i18n (ar/en), session state
  shared/ui/  page header, state views, side sheet, field errors, toast
  layout/     app shell (navigation rail, branch switcher)
  features/   one folder per screen area
docs/
  DESIGN.md      visual design system and why
  DECISIONS.md   defaults chosen during the build
  OPERATIONS.md  deploy, update, back up, restore, monitor
  ZATCA-PHASE-2.md  Fatoora settings, secrets, onboarding, renewal
  phases/        one write-up per build phase
```

## Conventions

- Every error is RFC 7807 problem JSON with a `code` and, for validation, an `errors` map per field.
- Every business table has `CreatedAt`, `UpdatedAt`, `CreatedBy`, `UpdatedBy`, filled automatically.
- Branch access: admins see every branch; managers and cashiers only branches assigned to them. Services call
  `IBranchAccessService` before reading or writing branch data.
- Money and quantities are `decimal` in C# and `decimal(18,3)` (or tighter) in SQL. Never floating point.
- No secrets in the repo. Configuration comes from environment variables (see `.env.example`).
