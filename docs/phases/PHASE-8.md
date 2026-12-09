# Phase 8: ZATCA monitoring and production hardening

## Objective
Show whether each branch's invoices meet the ZATCA e-invoicing rules and catch tampering, and make the stack safe to
run in production: refuse unsafe settings, send security headers, expose health checks, log in a form tools can read,
and document how to deploy, back up and restore.

## Assumptions
`docs/DECISIONS.md` rows 62 to 68. ZATCA phase 2 integration is out of this build (row 63).

## Architecture and flow
- **Hash chain**: `SalesService.CreateAsync` sets `PreviousHash` from `InvoiceSequence.LastHash` (or the ZATCA
  genesis value), computes `InvoiceHash` with `InvoiceHashChain.Compute` and stores it back on the sequence row in the
  same save. The sequence row's concurrency token already makes concurrent tills retry, so the chain cannot fork.
- **Monitor**: `ZatcaMonitorService.CheckAsync(branch, from, to)` runs the seller and invoice checks and returns
  each check's status, count and up to 20 examples. `NotificationService.ScanAsync` runs it for the last 7 days and
  raises a `ZatcaIssue` alert per failing check.
- **Hardening**: `StartupChecks.Validate` (fail fast), `UseApiSecurityHeaders`, HSTS behind a flag, `/health/live` and
  `/health/ready`, `appsettings.Production.json` (JSON console logs, Kestrel limits), nginx config with a CSP written
  at container start, Compose restart policies, health checks and log rotation.

## Database changes (migration `Phase8Zatca`)
- `SaleInvoices.InvoiceHash` (64), `SaleInvoices.PreviousHash` (100), `InvoiceSequences.LastHash` (64).
- `Notifications.Kind` gains `ZatcaIssue` (stored as text, no schema change).

## API
| Method | Path | Who |
|--------|------|-----|
| GET | `/api/zatca/compliance?branchId=&from=&to=` | Manager, Admin |
| GET | `/health/live`, `/health/ready`, `/health` | Anyone |

## Screens
- **E-invoicing** (`/zatca`, Office menu): date range with quick ranges; board with the overall result in amber,
  invoices checked (simplified and standard), invoices in the chain and phase 2 status; seller checks with a link to
  company details; invoice checks with counts and the affected invoices linked; a plain explanation of phase 2.
- Alerts show e-invoicing failures; the bell counts them.

## Files
- Domain: `SaleInvoice.InvoiceHash/PreviousHash`, `InvoiceSequence.LastHash`, `NotificationKind.ZatcaIssue`.
- Application: `Zatca/` (`InvoiceHashChain`, `ZatcaContracts`, `ZatcaMonitorService`); `SalesService`, `NotificationService`.
- Infrastructure: `SalesConfigurations`, migration `Phase8Zatca`.
- Api: `Controllers/ZatcaController.cs`, `Infrastructure/SecurityHeaders.cs` (headers and `StartupChecks`), `Program.cs`,
  `appsettings.json` (`Zatca`), `appsettings.Production.json`.
- Tests: `Phase8Tests.cs`; `Phase7Tests` gives the test company an Arabic name.
- Web: `features/zatca/` (`zatca`, `zatca-text`, `zatca.scss`), alert text, models, routes, menu, translations,
  `angular.json` (no critical-CSS inlining), `nginx/default.conf`, `docker-entrypoint.d/40-app-config.sh`, `Dockerfile`.
- Ops: `compose.yaml`, `.env.example`, `docs/OPERATIONS.md`, README.

## Commands
```bash
cd api && dotnet ef database update -p src/GasStation.Infrastructure -s src/GasStation.Api && dotnet test
cd ../web && npx ng test --watch=false && npx ng build
cp .env.example .env && docker compose up -d --build   # on a machine with Docker
```

## Verification
- `dotnet test`: 49 tests pass (4 new: chain links and genesis, a changed total and a deleted invoice are reported;
  seller checks, the ZATCA alert, the range limit and manager-only access; security headers and health endpoints;
  unsafe production settings refused, three cases).
- `ng test`: 22 pass. `ng build` (production) passes.
- The production build was served with the exact CSP from the nginx snippet: sign-in, Today, reports, sales and the
  printed invoice with its QR code work with no CSP errors.
- Seeded demo with 48 invoices over two weeks: every check passes; an alert raised for a missing Arabic company name
  cleared on the next scan after the name was added.
- axe-core clean on the E-invoicing page and Alerts in Arabic and English.
- Not run here: `docker compose up` (no Docker daemon in the build environment). `compose.yaml` parses and
  `dotnet publish -c Release` (what the API Dockerfile runs) succeeds.

## Acceptance criteria
- [x] Every new sale is chained to the one before it; changing or deleting a stored invoice is reported with the
      invoice number.
- [x] Managers see, per branch and range, whether seller details and invoices meet the ZATCA rules the app enforces,
      and failures raise alerts by themselves.
- [x] The API will not start in production with an unsafe key, missing database or wildcard CORS.
- [x] Both containers send security headers; health, logging, backups, restore and key rotation are documented.
