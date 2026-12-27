# Forecourt: gas station management

Forecourt runs the daily work of one company's gas stations in Saudi Arabia: pumps and tanks, shifts, sales, cash and
bank, fuel purchasing, reports and ZATCA e-invoicing. It works in Arabic (right to left, the default) and English.

| Part | Stack |
|------|-------|
| `api/` | ASP.NET Core Web API on .NET 10, EF Core 10, SQL Server, ASP.NET Identity with JWT |
| `web/` | Angular 22 (standalone components, signals), SCSS, no UI kit |
| Deployment | Docker Compose: SQL Server, the API, and nginx serving the web app |

## What it does

| Area | Features |
|------|----------|
| Station | Tanks, pumps, nozzles, fuel prices with start times, calibration, fault log |
| Shifts and sales | Pump readings and cash count per shift. Each branch enters sales one by one, or as shift totals from the pump meters |
| Stock | Fuel deliveries, tank dips, book stock against measured stock, days left per tank, how much fuel to order |
| Money | Cash office, bank book, expenses, transfers between branches with admin approval, day close |
| Purchasing | Suppliers, purchase orders, supplier bills, one payment across several bills |
| Reports | Daily, sales, fuel margin and VAT reports, dashboard, alerts, audit log |
| Morning report | Yesterday's figures by email each morning, with a PDF, in Arabic or English |
| E-invoicing | ZATCA phase 1, and phase 2 (Fatoora) reporting and clearance |

### Roles

| Role | Access |
|------|--------|
| Admin | Every branch, plus users, branches, the audit log and ZATCA onboarding |
| Manager | Assigned branches, including money, purchasing, reports and day close |
| Cashier | Assigned branches: shifts, sales, stock and station screens |

People can register themselves. The account stays pending until an admin approves it and picks a role and branches.

## Run it for development

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), [Node.js](https://nodejs.org) 22.22.3 or later in
the 22 line (or 24.15+), and SQL Server. To try it without SQL Server, see [the SQLite demo](#quick-demo-without-sql-server).

### 1. API settings

The API needs a token key and a first admin password. Keep them in User Secrets, which are stored outside the repo.
In PowerShell, this makes a random key and saves both:

```powershell
cd api
$b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b)
dotnet user-secrets set "Jwt:Key" ([Convert]::ToBase64String($b)) --project src/GasStation.Api
dotnet user-secrets set "Seed:AdminPassword" "<password>" --project src/GasStation.Api
```

In bash, use `"$(openssl rand -base64 48)"` as the key. The password needs at least 8 characters, with upper case, lower
case and a digit. It is used only to create the first admin; it doesn't change an account that already exists.

Two other defaults are in `api/src/GasStation.Api/appsettings.Development.json`: the first admin's email,
`admin@example.com`, and the SQL Server instance `.\SQLEXPRESS` with Windows sign-in. To change them, set
`Seed:AdminEmail` or `ConnectionStrings:Default` the same way:

```powershell
dotnet user-secrets set "ConnectionStrings:Default" "Server=<server>;Database=GasStation;User Id=<user>;Password=<password>;TrustServerCertificate=True" --project src/GasStation.Api
```

In Visual Studio you can edit the same values: right-click **GasStation.Api** and choose **Manage User Secrets**.

### 2. Start the API

In Visual Studio, open `api/GasStation.slnx`, set **GasStation.Api** as the startup project and run the **http**
profile. Or from a terminal:

```bash
cd api
dotnet run --project src/GasStation.Api --launch-profile http
```

The API listens on http://localhost:5277. On start it applies the database migrations and adds a company, a `MAIN`
branch, the fuels, the system lists and the first admin if they are missing. The API reference is at
http://localhost:5277/scalar/v1 (development only).

### 3. Start the web app

```bash
cd web
npm ci
npm start
```

Open http://localhost:4200 and sign in as the admin. The development server forwards `/api` to the API.

### Quick demo without SQL Server

This runs the API on a SQLite file. Set the token key and admin password from step 1 first. Use it for demos only.
Migrations don't apply to SQLite, so delete `demo.db` after an update that changes the database.

```powershell
# PowerShell
cd api
$env:Database__Provider = "Sqlite"
$env:ConnectionStrings__Default = "Data Source=demo.db"
dotnet run --project src/GasStation.Api --launch-profile http
```

```bash
# bash
cd api
export Database__Provider=Sqlite
export ConnectionStrings__Default="Data Source=demo.db"
dotnet run --project src/GasStation.Api --launch-profile http
```

## Run it with Docker

```bash
cp .env.example .env        # then replace the example passwords and JWT_KEY
docker compose up -d --build
```

Open http://localhost:8080 and sign in with `SEED_ADMIN_EMAIL` and `SEED_ADMIN_PASSWORD`. The API won't start while
`JWT_KEY` is the example value or shorter than 32 characters. SQL Server is reachable only from the API container.

Before you put it on a server, read [docs/OPERATIONS.md](docs/OPERATIONS.md). It covers HTTPS, updates, backups and
restore.

## Configuration

Docker reads `.env`; [.env.example](.env.example) lists every variable with a comment. For local development, put the
same settings in User Secrets under the API names.

| Purpose | `.env` | API setting |
|---------|--------|-------------|
| Database | `MSSQL_SA_PASSWORD`, `DB_NAME` | `ConnectionStrings:Default` |
| Sign-in tokens | `JWT_KEY` | `Jwt:Key` |
| First admin | `SEED_ADMIN_EMAIL`, `SEED_ADMIN_PASSWORD` | `Seed:AdminEmail`, `Seed:AdminPassword` |
| Address people open the app at | `CORS_ALLOWED_ORIGIN` | `Cors:AllowedOrigins`, `Email:AppUrl` |
| Morning report email | `EMAIL_HOST` and the other `EMAIL_*` | `Email:*` |
| ZATCA phase 2 | `ZATCA_PHASE2_ENABLED`, `ZATCA_ENVIRONMENT`, `ZATCA_KEY_ENCRYPTION_KEY` | `Zatca:*` |

- **Morning report:** no email is sent until the email account is set. The time, addresses and language are set per
  branch in the app, under Settings, Automation.
- **ZATCA phase 2:** it is off by default, and each branch must be onboarded first. Follow
  [docs/ZATCA-PHASE-2.md](docs/ZATCA-PHASE-2.md).

## Tests

```bash
scripts/check.sh all        # or: api, web
```

This builds both parts, runs all tests and prints only failures; full logs go to `.logs/`. On Windows, run it in Git Bash.
The API tests use in-memory SQLite, so they don't need SQL Server. To run the steps yourself:

```bash
cd api && dotnet test
cd web && npx ng build && npx ng test --watch=false
```

## Database migrations

The API applies migrations on start, both in development and in Docker. To add one after changing an entity:

```bash
cd api
dotnet tool restore
dotnet ef migrations add <Name> -p src/GasStation.Infrastructure -o Persistence/Migrations
dotnet ef migrations script --idempotent -p src/GasStation.Infrastructure -o migrate.sql   # to review the SQL
```

`dotnet ef database update` reads the environment variable `ConnectionStrings__Default`, not User Secrets.

## Project layout

```
api/
  src/GasStation.Domain          entities and enums, no dependencies
  src/GasStation.Application     one folder per module: services, DTOs, validators
  src/GasStation.Infrastructure  DbContext, migrations, Identity, seeding, ZATCA client, PDF and email
  src/GasStation.Api             controllers, access policies, background jobs, Program.cs
  tests/GasStation.Tests         integration tests through HTTP
web/src/app/
  core/                          API client, sign-in, translations (ar, en), session state
  shared/ui/                     shared interface parts
  layout/                        app shell: navigation and branch switcher
  features/                      one folder per screen area
docs/                            guides and design notes
scripts/check.sh                 build and test runner
```

Coding conventions are in [CLAUDE.md](CLAUDE.md).

## Documentation

| Document | Contents |
|----------|----------|
| [PLAN.md](docs/PLAN.md) | Every module, its status and where its code is |
| [OPERATIONS.md](docs/OPERATIONS.md) | Deploy, update, back up, restore, monitor |
| [DEMO-HOSTING.md](docs/DEMO-HOSTING.md) | Put a client demo online on a free host |
| [ZATCA-PHASE-2.md](docs/ZATCA-PHASE-2.md) | Fatoora settings, onboarding, certificate renewal |
| [DECISIONS.md](docs/DECISIONS.md) | Choices made during the build, and why |
| [DESIGN.md](docs/DESIGN.md) | Visual design |
| [ACCESSIBILITY.md](docs/ACCESSIBILITY.md) | Accessibility checks |
| [phases/](docs/phases) | How each module works: rules, database changes, API |
