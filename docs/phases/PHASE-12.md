# Phase 12: Fuel order suggestion, morning report

## Objective
Tell staff which fuel to order today and how much, and email the owner yesterday's figures every morning.

## Assumptions
- `docs/DECISIONS.md` rows 103 to 110. Scope approved by Arun on 2026-12-23.

## Architecture and flow
- **Pace** (`Stock/TankPace`): litres a day and days left per tank, shared with the tank outlook.
- **Advice** (`FuelOrderService`, `FuelOrderMath`): per fuel, order today, later, already ordered or not enough sales.
- **Summary** (`DailySummaryService`): the day against the day before and the daily average, shifts, pumps, forecast.
- **Output** (`Infrastructure/Reports`): `SummaryPdf` (two A4 pages), `SummaryEmail` (HTML and text), Arabic or English.
- **Sending** (`MorningReportWorker`, every minute, calls `MorningReportService.SendDueAsync`): the row is claimed
  before sending, so two servers do not both send. `Email:SendEnabled=false` turns the job off.

## Database changes (migration `Phase12Automation`)
- New `BranchAutomations` (one row per branch). `Tanks`: `+StartingDailyLitres`.

## API
| Method | Path | Who |
|--------|------|-----|
| GET | `/api/stock/orders?branchId=` | all roles |
| GET | `/api/automation?branchId=` | Manager, Admin |
| PUT | `/api/automation` | Admin |
| POST | `/api/automation/test-email?branchId=` | Admin |
| GET | `/api/reports/daily-summary.pdf?branchId=&day=&language=` | Manager, Admin |

## Web
- `/fuel-order`: advice per fuel. Managers get "Create order", which opens a filled-in purchase order.
- `/settings/automation`: morning report and order rules of the selected branch.
- `/reports`, Daily: "Summary PDF" on each opened day.

## Verification
- `Phase12AutomationTests`, `recipients.spec.ts`. Email account setup: `docs/OPERATIONS.md`.
