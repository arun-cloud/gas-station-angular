# Phase 7: reports, audit log, dashboards, alerts

## Objective
Give managers a Today page, sales/margin/VAT reports they can export, alerts that find problems without anyone
looking for them, and give admins a record of who changed what.

## Assumptions
`docs/DECISIONS.md` rows 54 to 61.

## Architecture and flow
- **Audit trail**: `AuditTrailInterceptor` (Infrastructure) runs after `AuditableEntityInterceptor` on every save and
  adds `AuditLog` rows for the tracked changes, with old and new values per field as JSON. `AuthService` adds
  `SignedIn` and `SignInFailed` rows. `GET /api/audit-logs` filters by date, record type, action, user, branch and
  record id.
- **Alerts**: `NotificationService.ScanAsync(branchId)` works out what is true now (low tanks, cash and stock
  variances, overdue bills, calibration, pump faults), upserts by key and resolves what has cleared.
  `Api/Jobs/NotificationScanner` (a hosted service) runs it for every active branch on a timer. The web app builds the
  sentence from the alert kind and its stored values, so it shows in Arabic or English.
- **Reports** (`ReportService`): sales by day, fuel and payment method; fuel margin from delivery costs; VAT summary.
- **Dashboard** (`DashboardService`): one call returns today's sales, the last 14 days, tank levels, the open shift,
  unread alerts and, for managers, safe balance, owed, overdue, month expenses and last closed day. The overview
  returns one row per branch the user can open.

## Database changes (migration `Phase7Insights`)
- `AuditLogs`: indexes `OccurredAt`, `(EntityType, EntityId)`, `(UserId, OccurredAt)`, `(BranchId, OccurredAt)`.
- `Notifications`: unique `Key`, index `(BranchId, ResolvedAt, RaisedAt)`.
- `NotificationReads`: key `(NotificationId, UserId)`.

## API
| Method | Path | Who |
|--------|------|-----|
| GET | `/api/audit-logs?from=&to=&entityType=&action=&userId=&branchId=&search=`, `/api/audit-logs/entity-types` | Admin |
| GET | `/api/notifications?branchId=&includeResolved=`, `/api/notifications/unread-count?branchId=` | All |
| POST | `/api/notifications/{id}/read`, `/api/notifications/read-all?branchId=` | All |
| POST | `/api/notifications/scan?branchId=` | Manager, Admin |
| GET | `/api/reports/sales`, `/margin`, `/vat` `?branchId=&from=&to=` | Manager, Admin |
| GET | `/api/dashboard?branchId=` (all), `/api/dashboard/overview` (Manager, Admin) | |

## Screens
- **Today** (`/`): amber takings on the day board with litres, invoices and the open shift; an alerts strip; takings
  for the last 14 days (column chart, today in amber); tank levels in each fuel's colour with the reorder line; for
  managers a money row (safe, owed, overdue, month expenses, last closed day) and an all-branches table.
- **Alerts** (`/notifications`) and the **bell** in the top bar with an unread badge (red when urgent).
- **Reports** (`/reports`): date range with quick ranges; Sales, Fuel margin and VAT tabs; Download CSV.
- **Audit log** (`/audit`, Admin): filters and a table with the field-by-field changes in an expandable row.

## Files
- Domain: `Entities/Insights.cs`.
- Application: `Insights/` (`InsightsContracts`, `AuditLogService`, `NotificationService`, `ReportService`,
  `DashboardService`); `IReconciliationService.WetStockForSystemAsync`.
- Infrastructure: `Interceptors/AuditTrailInterceptor.cs`, `Configurations/InsightsConfigurations.cs`, `AuthService`
  sign-in rows, migration `Phase7Insights`.
- Api: `Controllers/InsightsController.cs`, `Jobs/NotificationScanner.cs`, `Notifications` section in appsettings.
- Tests: `Phase7Tests.cs`.
- Web: `features/insights/` (`notifications`, `reports`, `audit`, `insights-api`, `alerts-store`, `alert-text`,
  `report-math` + spec, `insights.scss`), `features/dashboard/` rewritten, `shared/ui/column-chart.ts`, top-bar bell,
  routes, side menu, models, translations; `Formatter` strips Arabic direction marks from dates.

## Commands
```bash
cd api && dotnet ef database update -p src/GasStation.Infrastructure -s src/GasStation.Api && dotnet test
cd ../web && npx ng test --watch=false && npx ng build
```
Settings: `Notifications__ScanEnabled` (default true), `Notifications__ScanMinutes` (default 5).

## Verification
- `dotnet test`: 43 tests pass (4 new: audit rows and admin-only access with secrets hidden; alert raise, update,
  resolve and cashier filtering; sales, margin and VAT figures and range validation; dashboard and overview).
- `ng test`: 22 tests pass (4 new: date presets, CSV escaping, axis ticks, alert sentences).
- Browser check in Arabic and English with seeded data, including two weeks of sales history; axe-core clean on Today,
  Alerts, every report tab, the audit log with a row expanded, and with a chart column focused.

## Acceptance criteria
- [x] Every change to station records and every sign-in is in the audit log with before and after values; only admins
      can read it; secrets never appear.
- [x] Low tanks, cash and stock variances, overdue bills, calibration and pump faults raise alerts by themselves and
      clear when fixed; the bell shows the unread count.
- [x] Managers see sales by day, fuel and payment method, fuel margin and a VAT summary for any range up to a year,
      and can download each as CSV.
- [x] The Today page shows the day's takings, two weeks of history, tank levels, alerts and, for managers, money
      owed and held, plus every branch at a glance.
- [x] Loading, empty, error and permission states on every new screen; Arabic and English with right-to-left layout.
