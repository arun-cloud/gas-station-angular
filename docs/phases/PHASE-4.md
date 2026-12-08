# Phase 4: shifts, pump readings, cash management, fault log

## Objective
Account for every shift: meter readings per nozzle, cash in the drawer, drops to the safe, and the hand-over at close.
Run the branch safe and bank deposits. Log equipment faults and take pumps out of service while they are repaired.

## Assumptions
`docs/DECISIONS.md` rows 32 to 39.

## Architecture and flow
- **Open** (`POST /api/shifts`): one open shift per branch (service check + filtered unique index). Number = next for the
  business day. A reading row is created for every active nozzle, opening = nozzle totalizer. The float is booked out
  of the safe.
- **During**: sales attach to the open shift (`SaleInvoice.ShiftId`). Readings can be saved as a draft
  (`PUT /readings`). A drop (`POST /drops`) moves cash to the safe and cannot exceed the expected drawer.
- **Close** (`POST /close`): every nozzle needs a closing reading ≥ opening; test litres ≤ meter movement.
  Expected = float + cash sales − drops; variance = counted − expected; above the tolerance a note is required.
  Meter and invoiced litres are stored per nozzle, nozzle totalizers move to the closing reading, and the counted cash
  is booked into the safe.
- **Safe** (`/api/cash`, Manager/Admin): balance = sum of the ledger. Deposits need bank and slip number.
- **Faults** (`/api/maintenance`): any branch user reports; Manager/Admin update and resolve.

## Database changes (migration `Phase4Operations`)
- `Shifts`: unique `(BranchId, BusinessDay, Number)`, filtered unique `(BranchId) WHERE Status='Open'`, index `(BranchId, OpenedAt)`.
- `ShiftNozzleReadings`: unique `(ShiftId, NozzleId)`.
- `CashMovements`: indexes `(BranchId, OccurredAt)`, `(ShiftId, Kind)`.
- `MaintenanceLogs`: indexes `(BranchId, Status)`, `DispenserId`.
- `SaleInvoices.ShiftId` gains a foreign key to `Shifts`.
- `CompanySettings`: `RequireOpenShiftForSales` (true), `CashVarianceTolerance` (5.00).

## API
| Method | Path | Who |
|--------|------|-----|
| GET | `/api/shifts?branchId=&from=&to=&page=`, `/api/shifts/{id}` | branch users |
| GET | `/api/shifts/current?branchId=` (204 when none) | branch users |
| POST | `/api/shifts`, `/api/shifts/{id}/drops`, `/api/shifts/{id}/close` | branch users |
| PUT | `/api/shifts/{id}/readings` | branch users |
| GET | `/api/cash/safe?branchId=&kind=&page=` | Manager, Admin |
| POST | `/api/cash/deposits`, `/api/cash/adjustments` | Manager, Admin |
| GET/POST | `/api/maintenance` | branch users |
| PUT | `/api/maintenance/{id}` | Manager, Admin |

## Screens
- **Shift** (`/shift`): shift board (number, day, opened, expected drawer as the amber figure); meter sheet with closing
  and test inputs, live meter litres and "not invoiced" litres; drawer ledger with drops; close sheet with live
  short/over and a required note above tolerance. After closing, the shift report shows until the next shift opens.
- **Shift history** (`/shifts`, `/shifts/:id`): list with variance; read-only report.
- **Cash office** (`/cash`): safe balance, banked this month, ledger with type filter, deposit and adjustment sheets.
- **Faults** (`/maintenance`): open/resolved/all, job tickets with a severity edge, report and update sheets.
- **Till**: shows "No shift is open" with a link when sales need a shift.
- **Side menu** is grouped: At the pumps, Station, Office, Administration; it scrolls on short screens.

## Files
- Domain: `Entities/Operations.cs`; `CompanySettings` fields.
- Application: `Shifts/` (contracts, `ShiftService`, `PaymentMethods.Cash`), `Cash/`, `Maintenance/`; sales attach to shifts.
- Infrastructure: `Configurations/OperationsConfigurations.cs`, migration `Phase4Operations`, refresh grace in `AuthService`.
- Api: `Controllers/OperationsController.cs` (`ShiftsController`, `CashController`, `MaintenanceController`).
- Tests: `Phase4Tests.cs`; `Phase1Tests` refresh test updated; `Phase3Tests` opens a shift.
- Web: `features/shift/` (`shift`, `shift-report`, `shift-history`, `shift-api`, `shift-math` + spec), `features/cash/`,
  `features/maintenance/`, settings fields, grouped `layout/shell`.

## Commands
```bash
cd api && dotnet ef database update -p src/GasStation.Infrastructure -s src/GasStation.Api && dotnet test
cd ../web && npx ng test --watch=false && npx ng build
```

## Verification
- `dotnet test`: 31 tests pass (6 new: one open shift and opening snapshot, sales blocked without a shift, full close
  with drawer, meters, totalizer carry-over and safe balance, reading and variance-note validation, deposits limited to
  balance and manager-only, fault stops pump until resolved).
- `ng test`: 10 tests pass (3 new for shift math).
- Browser check in Arabic and English; axe-core clean on shift, close sheet, history, cash office, faults and report sheet.

## Acceptance criteria
- [x] A cashier opens a shift, records sales and drops, enters closing meters and counted cash, and closes it.
- [x] The shift report shows meter litres against invoiced litres and the cash short/over.
- [x] A manager sees the safe balance, records bank deposits and corrections with a reason.
- [x] Reporting a fault can stop sales on a pump; resolving it puts the pump back in service.
