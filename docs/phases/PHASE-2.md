# Phase 2: tanks, pumps, nozzles, fuel prices, calibration

## Objective
Model each branch's forecourt (tanks, dispensers, nozzles), keep a price history per branch and fuel, and track meter
calibration per nozzle.

## Assumptions
`docs/DECISIONS.md` rows 16 to 21.

## Architecture and flow
- `FuelProduct` is company-wide. `Tank` → `FuelProduct`; `Nozzle` → `Tank`, `Dispenser`; everything branch-scoped
  goes through `IBranchAccessService`.
- Price lookup for a sale (Phase 3): `IFuelPriceService.GetPriceAtAsync(branch, fuel, time)` returns the latest price
  with `EffectiveFrom <= time`, backed by the unique index `(BranchId, FuelProductId, EffectiveFrom)`.
- Calibration result is computed on the server: error % = (meter − measured) / measured × 100, pass when
  |error| ≤ tolerance. Next due defaults to test date + interval.

## Database changes (migration `Phase2Equipment`)
`FuelProducts` (unique code), `Tanks` (unique branch+number), `Dispensers` (unique branch+number),
`Nozzles` (unique dispenser+number, FK tank), `FuelPrices` (unique branch+fuel+start), `CalibrationRecords`
(index nozzle+date). `CompanySettings` gains `CalibrationTolerancePercent`, `CalibrationIntervalDays`.

## API
| Method | Path | Who |
|--------|------|-----|
| GET | `/api/fuel-products` | signed in |
| POST/PUT | `/api/fuel-products`, `/{id}`, `/{id}/active` | Admin |
| GET | `/api/tanks?branchId=` | branch users |
| POST/PUT | `/api/tanks`, `/{id}`, `/{id}/active` | Manager, Admin |
| GET | `/api/dispensers?branchId=` | branch users |
| PUT | `/api/dispensers/{id}/status` | branch users (flag a pump out of order) |
| POST/PUT | `/api/dispensers`, `/{id}`, `/{id}/active`, `/{id}/nozzles`, `/nozzles/{id}`, `/nozzles/{id}/active` | Manager, Admin |
| GET | `/api/fuel-prices/board?branchId=`, `/api/fuel-prices?branchId=` | branch users |
| POST | `/api/fuel-prices` | Manager, Admin |
| DELETE | `/api/fuel-prices/{id}` (scheduled only) | Manager, Admin |
| GET | `/api/calibrations?branchId=`, `/api/calibrations/due?branchId=` | branch users |
| POST | `/api/calibrations` | Manager, Admin |

## Screens
Forecourt (tank gauges with alert marker; pumps as islands with colour-coded nozzles), Fuel prices (price totem,
change price now or later for one or more branches, history with scheduled/in force/replaced), Calibration
(due list, record a test with live pass/fail, history), Settings → Fuels, and calibration fields in Tax and regional.

## Verification
- `dotnet test`: 15 tests pass (6 new: fill and low level, capacity validation, nozzle fuel from tank and duplicate
  number, tank deactivation blocked while nozzles use it, price board current + scheduled and cancel rules,
  no back-dated prices, calibration fail → overdue and pass → next due).
- Browser check in Arabic and English; axe-core clean on every screen.

## Acceptance criteria
- [x] A manager can set up tanks, pumps and nozzles for their branch.
- [x] A price change can start now or later, for several branches, and never rewrites history.
- [x] A failed calibration shows the nozzle as overdue.
