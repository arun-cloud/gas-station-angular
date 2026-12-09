# Phase 6: suppliers, purchase orders, supplier invoices, payments, expenses

## Objective
Buy fuel against purchase orders, match tanker deliveries to them, record what suppliers bill, pay those bills by bank
or from the safe, and record the branch's running costs.

## Assumptions
`docs/DECISIONS.md` rows 47 to 53.

## Architecture and flow
- **Suppliers** (`/api/suppliers`): company-wide master data with VAT number and payment terms. The list carries what
  the visible branches owe each supplier and how much is overdue.
- **Purchase orders** (`/api/purchase-orders`): branch, supplier, one line per fuel (litres, cost per litre before
  VAT). `StockService.ReceiveDeliveryAsync` accepts `purchaseOrderId`: it checks branch, status and fuel, adds the
  litres to the line and refreshes the status (`PurchaseOrderRules`). Cancel (nothing received) or close short.
- **Supplier invoices** (`/api/supplier-invoices`): optionally linked to an order of the same supplier and branch.
  Payments (`POST {id}/payments`) use a payment method from the reference list; `CASH` checks and debits the safe.
  The list returns owed, overdue and due-in-7-days totals for the branch.
- **Expenses** (`/api/expenses`): category from `EXPENSE_CATEGORY`, total and VAT from the receipt, paid from the
  safe (debits the safe ledger) or by bank. Void with a reason. The list returns the period total, VAT and totals by
  category.

## Database changes (migration `Phase6Purchasing`)
- `Suppliers`: unique `Code`, index `Name`.
- `PurchaseOrders`: unique `(BranchId, Number)`, index `(BranchId, Status, OrderedAt)`, `SupplierId`.
- `PurchaseOrderLines`: unique `(PurchaseOrderId, FuelProductId)`.
- `SupplierInvoices`: unique `(SupplierId, InvoiceNumber)`, index `(BranchId, Status, DueDate)`, `PurchaseOrderId`.
- `SupplierPayments`: index `(BranchId, PaidAt)`, `SupplierId`.
- `Expenses`: indexes `(BranchId, ExpenseDate)`, `(BranchId, CategoryCode)`.
- `FuelDeliveries.SupplierId` and `PurchaseOrderId` gain foreign keys.
- `CashMovements.Kind` gains `SupplierPayment` and `Expense` (stored as text, no schema change).

## API (all Manager or Admin)
| Method | Path |
|--------|------|
| GET/POST | `/api/suppliers?search=&active=`; GET/PUT `/api/suppliers/{id}` |
| GET/POST | `/api/purchase-orders?branchId=&supplierId=&status=&receivable=`; GET `/{id}`; POST `/{id}/cancel`, `/{id}/complete` |
| GET/POST | `/api/supplier-invoices?branchId=&supplierId=&status=&open=&overdue=`; GET `/{id}`; POST `/{id}/payments`, `/{id}/cancel` |
| GET/POST | `/api/expenses?branchId=&from=&to=&categoryCode=`; POST `/{id}/void` |
| POST | `/api/stock/deliveries` now takes optional `supplierId` and `purchaseOrderId` |

## Screens
- **Purchase orders** (`/purchases`): list with a received-of-ordered gauge; New order sheet with fuel lines and live
  before-VAT, VAT and total. **Order** (`/purchases/:id`): total board, one bar per fuel line filling in the fuel's
  colour as deliveries arrive, deliveries and invoices, cancel, close short, record supplier invoice.
- **Supplier bills** (`/payables`): owed (amber), overdue and due-in-7-days board; To pay, Overdue, Paid, All;
  record invoice (pre-filled when opened from an order), record payment with history, cancel.
- **Expenses** (`/expenses`): month and category filters; board with the month's spend and bars by category; record
  and void sheets.
- **Suppliers** (`/suppliers`): searchable list with owed and overdue; add and edit sheet.
- **Receive delivery** sheet: pick an open order for the tank's fuel, or a supplier.
- **Cash office** filter includes supplier payments and expenses.

## Files
- Domain: `Entities/Purchasing.cs`; `CashMovementKind` additions.
- Application: `Purchasing/` (contracts and validators, `SupplierService`, `PurchaseOrderService`,
  `SupplierInvoiceService`, `ExpenseService`, `PurchaseOrderRules`); `StockService` delivery matching.
- Infrastructure: `Configurations/PurchasingConfigurations.cs`, `Persistence/SupplierNames.cs` (real lookup),
  migration `Phase6Purchasing`.
- Api: `Controllers/PurchasingController.cs`.
- Tests: `Phase6Tests.cs`.
- Web: `features/purchasing/` (`suppliers`, `purchases`, `purchase-order`, `payables`, `expenses`, `purchasing-api`,
  `order-math` + spec, `sheet-state`, shared `purchasing.scss`), stock delivery sheet, routes, side menu.

## Commands
```bash
cd api && dotnet ef database update -p src/GasStation.Infrastructure -s src/GasStation.Api && dotnet test
cd ../web && npx ng test --watch=false && npx ng build
```

## Verification
- `dotnet test`: 39 tests pass (4 new: supplier validation, uniqueness and manager-only access; deliveries fill
  orders, 98% rule, close short, cancel and numbering; invoice payments by bank and from the safe, overdue totals;
  safe-paid expenses and voids).
- `ng test`: 18 tests pass (4 new for order math).
- Browser check in Arabic and English with seeded data; axe-core clean on all four screens, the order page, every
  sheet and the delivery sheet.

## Acceptance criteria
- [x] A manager adds suppliers and raises a fuel order; the order fills as tankers deliver against it.
- [x] Supplier bills show what is owed, overdue and due soon; payments settle them, cash ones from the safe.
- [x] Expenses are recorded by category, paid from the safe or bank, and can be voided with a reason.
