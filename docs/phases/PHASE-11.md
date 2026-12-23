# Phase 11: Shift totals from pump meters, daily report

## Objective
Some stations write down opening and closing meters instead of every sale. Let a branch work that way, and show each
day's fuel, money and balances in one report.

## Assumptions
- `docs/DECISIONS.md` rows 93 to 102. Scope approved by Arun on 2026-12-23.

## Architecture and flow
- **Setting**: Branches, "How sales are entered" (`Branch.SalesEntry`).
- **Shift close** (`ShiftService.BookMeterSalesAsync`): closing meters, card machine total and counted cash are sent in
  one request. Meter litres not already invoiced become `MeterSale` rows, tank stock goes down, the card total goes to
  the bank book and counted cash to the safe. A gap over the tolerance needs a note.
- **Other reports**: `MeterSalesQueries` adds meter sales to the sales summary, sales, margin and VAT reports,
  dashboards and day close. They use payment method code `CARD` for the card machine part (labelled in the web app).
- **Daily report** (`DailyReportService`): one row per business day with litres, sales, card, cash, expenses, supplier
  payments, safe and bank balances, and stock per fuel.

## Database changes (migration `Phase11ShiftTotals`)
- New `MeterSales`. `Branches`: `+SalesEntry`. `Shifts`: `+CardTotal, MeterCardAmount`. `BankEntries`: `+ShiftId`.

## API
| Method | Path | Who |
|--------|------|-----|
| POST | `/api/shifts/{id}/close` (`cardTotal` added) | as before |
| PUT | `/api/branches/{id}` (`salesEntry` added; left out keeps the current value) | Admin |
| GET | `/api/reports/daily?branchId=&from=&to=` | Manager, Admin |

## Web
- `/shift`: a shift-totals branch gets "Pump meters", "Card and cash" and "Check" with live totals.
- `/reports`: "Daily" is the first tab, with chart, days that open for detail, CSV and print.

## Verification
- `Phase11ShiftTotalsTests`, `shift-math.spec.ts`, `report-math.spec.ts`.
- A month of real station figures replayed in Sqlite demo mode matched the station's own totals to within 0.01.
