# Phase 3: sales and invoices

## Objective
Let cashiers record fuel sales at the pump and give the customer a ZATCA-compliant receipt; let managers find, review
and void sales, and see the day's takings.

## Assumptions
`docs/DECISIONS.md` rows 22 to 31. Loyverse is not used; sales are entered in this app.

## Architecture and flow
1. Till (`/sales/new`) loads pumps, the branch price board and the `PAYMENT_METHOD` list.
2. The cashier picks a pump, then a nozzle (fuel), enters an amount or litres. `sale-math.ts` previews the pump
   readout (sale, litres, price, VAT) using the same rounding as the server.
3. `POST /api/sales` → `SalesService.CreateAsync`:
   - checks branch access, that the nozzle belongs to the branch, is active, and its pump is not under maintenance;
   - finds the price in force now (`IFuelPriceService.GetPriceAtAsync`), 422 when there is none;
   - computes litres or amount and the VAT split, checks payments add up to the total (±0.01) and use active methods;
   - takes the next number from `InvoiceSequences` (concurrency token, retried up to 5 times);
   - writes invoice, lines and payments, and lowers each tank's book stock, in one `SaveChanges`.
   A repeat with the same `clientReference` returns the existing invoice.
4. The receipt (`/sales/:id`) shows seller, VAT number, lines, totals and the ZATCA TLV QR, and prints at 80 mm.
5. Void (`POST /api/sales/{id}/void`, Manager/Admin) marks the invoice voided with a reason and returns the litres.
6. Takings (`GET /api/sales/summary`) group completed sales by fuel and payment method for a business-day range.

Business day: `BusinessDay.Of(utc, timeZone, cutoff)`; a sale before the cut-off belongs to the previous day.

## Database changes (migration `Phase3Sales`)
- `SaleInvoices`: unique `(BranchId, Number)`, unique `(BranchId, ClientReference)`, indexes `(BranchId, BusinessDay)`,
  `(BranchId, IssuedAt)`, `CashierId`, `ShiftId` (filled in Phase 4). Money columns `decimal(18,2)`, VAT rate `(5,2)`.
- `SaleInvoiceLines`: unique `(InvoiceId, LineNo)`, FKs to nozzle, tank, fuel (restrict).
- `SalePayments`: index on `Method`.
- `InvoiceSequences`: key `(BranchId, Year)`, concurrency token `Version`.

## API
| Method | Path | Who |
|--------|------|-----|
| POST | `/api/sales` | branch users |
| GET | `/api/sales?branchId=&from=&to=&status=&paymentMethod=&search=&page=` | branch users |
| GET | `/api/sales/summary?branchId=&from=&to=` (defaults to today's business day) | branch users |
| GET | `/api/sales/{id}` | branch users |
| POST | `/api/sales/{id}/void` | Manager, Admin |

## Files
- Domain: `Entities/Sales.cs`
- Application: `Common/BusinessDay.cs` (`BusinessDay`, `Vat`), `Sales/SalesContracts.cs`, `Sales/SalesService.cs`,
  `Sales/ZatcaQr.cs`; `IAppDbContext` gains the sales sets and `DiscardChanges()`.
- Infrastructure: `Persistence/Configurations/SalesConfigurations.cs`, `Identity/UserDirectory.cs`, migration.
- Api: `Controllers/SalesController.cs`
- Tests: `Phase3Tests.cs`
- Web: `features/sales/` (`sales-api.ts`, `sale-math.ts` + spec, `new-sale.*`, `sales-list.*`, `invoice.*`,
  `bilingual.ts`), `shared/ui/qr-code.ts`, dashboard "Today's sales", nav, i18n keys, print styles.

## Commands
```bash
cd api
dotnet ef database update -p src/GasStation.Infrastructure -s src/GasStation.Api   # applies Phase3Sales
dotnet test
cd ../web && npm install && npx ng test --watch=false && npx ng build
```

## Verification
- `dotnet test`: 25 tests pass (10 new: VAT split, business-day cut-off, QR TLV, litre sale numbering and stock,
  amount sale with split payment, idempotent retry, payment total and unknown method rejected, quantity-and-amount
  rejected, B2B standard invoice and VAT number check, void rules and summary, no price → 422).
- `ng test`: 7 tests pass (4 new for `previewSale`).
- Browser check in Arabic and English (till, sales list, receipt, dashboard); axe-core clean, including the till with
  split payment and tax-invoice fields open.

## Acceptance criteria
- [x] A cashier can record a sale by amount or by litres, with one or two payment methods.
- [x] The receipt carries invoice number, seller VAT number, VAT breakdown and a ZATCA QR, in Arabic and English.
- [x] Pressing "Record sale" twice after a network error creates one invoice.
- [x] A manager can void a sale with a reason; it stays on record and the litres return to the tank.
- [x] Today's takings by fuel and payment method show on the dashboard and the sales list.
