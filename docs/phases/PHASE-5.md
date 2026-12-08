# Phase 5: tank dips, fuel deliveries, wet stock, day close

## Objective
Compare what the tanks physically hold with what the books say, receive fuel deliveries against the tank book, and
close each business day once sales, meters, cash and stock have been checked, so it can no longer change.

## Assumptions
`docs/DECISIONS.md` rows 40 to 46.

## Architecture and flow
- **Dip** (`POST /api/stock/dips`): measured litres, optional height and water. The service stores the book level at
  the time of the dip. `adjustBook` (Manager/Admin) sets the tank's book to the dip. Over capacity is refused.
- **Delivery** (`POST /api/stock/deliveries`, Manager/Admin): note number (unique per branch), note and received
  litres, truck, driver, optional cost per litre. Received litres raise the tank book; the short is note − received.
- **Wet stock** (`GET /api/reconciliation/wet-stock`): for each pair of consecutive dips on a tank, opening dip +
  deliveries − litres sold in between = expected; closing dip − expected = variance; flagged against the tolerance.
- **Day** (`GET /api/reconciliation/day`): sales summary, shifts, meter vs invoiced litres, expected vs counted cash,
  banked cash, deliveries and the wet stock periods ending that day, plus blockers (`OpenShift`, `FutureDay`).
- **Close** (`POST /api/reconciliation/day/close`): stores a `DayClose` snapshot. `DayLock` then refuses sales,
  voids and shift opening for that branch and day.

## Database changes (migration `Phase5Stock`)
- `TankDips`: indexes `(TankId, MeasuredAt)`, `(BranchId, MeasuredAt)`.
- `FuelDeliveries`: unique `(BranchId, DeliveryNoteNumber)`, indexes `(TankId, DeliveredAt)`, `(BranchId, DeliveredAt)`,
  `SupplierId`, `PurchaseOrderId` (both filled from Phase 6).
- `DayCloses`: unique `(BranchId, BusinessDay)`.
- `CompanySettings.WetStockTolerancePercent` (0.5).

## API
| Method | Path | Who |
|--------|------|-----|
| GET/POST | `/api/stock/dips?branchId=&tankId=&page=` | branch users (book reset: Manager, Admin) |
| GET | `/api/stock/deliveries?branchId=&tankId=&page=` | branch users |
| POST | `/api/stock/deliveries` | Manager, Admin |
| GET | `/api/reconciliation/wet-stock?branchId=&tankId=&from=&to=` | Manager, Admin |
| GET | `/api/reconciliation/day?branchId=&day=` | Manager, Admin |
| POST | `/api/reconciliation/day/close` | Manager, Admin |
| GET | `/api/reconciliation/closed-days?branchId=&page=` | Manager, Admin |

## Screens
- **Tanks and deliveries** (`/stock`): an upright gauge per tank filled to its book level in the fuel's colour (red when
  below the low level), with Record dip and Receive delivery. Dip sheet shows the live difference from the book;
  delivery sheet shows the book after receipt against capacity. Dips and Deliveries history tabs.
- **Day close** (`/reconciliation`, Manager/Admin): day stepper; the day board with takings as the amber figure and a
  stamped Open/Closed seal; blockers; four close-out checks (shifts closed, every litre invoiced, cash matches, tanks
  agree with the book) each with a mark and its figures; takings by payment; money and fuel in; shifts; wet stock
  periods with loss/gain flags; Close day sheet with notes. Closed days tab lists every closed day.
- Settings > General: wet stock tolerance.

## Files
- Domain: `Entities/Stock.cs`; `CompanySettings.WetStockTolerancePercent`.
- Application: `Stock/` (contracts, `StockService`), `Reconciliation/` (contracts, `ReconciliationService`, `DayLock`).
- Infrastructure: `Configurations/StockConfigurations.cs`, `Persistence/SupplierNames.cs`, migration `Phase5Stock`.
- Api: `Controllers/StockController.cs` (`StockController`, `ReconciliationController`).
- Tests: `Phase5Tests.cs`.
- Web: `features/stock/`, `features/reconciliation/` (`reconciliation`, `close-out` + spec), routes, side menu.

## Commands
```bash
cd api && dotnet ef database update -p src/GasStation.Infrastructure -s src/GasStation.Api && dotnet test
cd ../web && npx ng test --watch=false && npx ng build
```

## Verification
- `dotnet test`: 35 tests pass (4 new: delivery raises the book, duplicate note refused, manager-only; dip compared
  with the book and reset; wet stock dip to dip; a closed day locks sales, voids and shifts).
- `ng test`: 14 tests pass (4 new for close-out checks).
- Browser check in Arabic and English, including a full close of a seeded day; axe-core clean on both screens, the
  dip and delivery sheets and both tabs.

## Acceptance criteria
- [x] Staff record tank dips and see the difference from the book.
- [x] A manager receives a delivery against its note; the tank book rises and a duplicate note is refused.
- [x] Wet stock shows loss or gain per tank between dips, against a configurable tolerance.
- [x] A manager reviews a business day and closes it; afterwards nothing can be sold, voided or opened on that day.
