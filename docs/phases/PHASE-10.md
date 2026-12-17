# Phase 10: Bank book, supplier payments across bills, branch transfers, days left per tank

## Objective
Show where the money is (each branch's safe and bank, and the total), let one supplier payment cover several bills
(including other branches' bills, with partial amounts), track what branches owe each other through transfers that
the owner approves, and tell the manager how many days each tank has before it reaches reorder level and runs dry.

## Assumptions
- `docs/DECISIONS.md` rows 81 to 92.
- Scope agreed with Arun on 2026-12-17. Deferred: suggested order quantity (needs about a month of sales) and the
  shortage-per-attendant report.

## Architecture and flow
- **Bank book** (`Treasury/BankService`): bank accounts per branch (Admin creates; opening balance is an entry).
  `BankEntry` is a signed ledger. Deposits (Cash), bank supplier payments, bank expenses (and their voids) and
  transfers write entries automatically; card settlements, withdrawals, charges and other in/out are entered by hand.
  A withdrawal also adds cash to the safe.
- **Supplier payments** (`Purchasing/SupplierPaymentService`): `POST /api/supplier-payments` takes a paying branch,
  method, optional bank account and a list of `{ invoiceId, amount }`. Each part must fit what is left on its bill.
  It writes one cash movement (safe) or one bank entry, and for every other branch whose bill it paid, an approved
  `BillPayment` branch transfer (that branch now owes the payer). The old single-bill endpoint calls this service.
- **Branch transfers** (`Treasury/BranchTransferService`): money from a safe or bank account to another branch's
  safe or account. Admin transfers are booked at once; a Manager's wait as Pending until an Admin approves or rejects;
  the creator can withdraw a pending one. Booking writes both sides' ledgers. `position` nets each branch pair into
  "who owes whom" and returns cash, bank and total per branch.
- **Days left** (`StockService.OutlookAsync`): average daily litres sold per tank over the last 28 days (from the first
  sale if newer); needs 7 days of history to be "reliable". Returns days to reorder level, days to empty, reorder-by date.

## Database changes (migration `Phase10Treasury`)
- New `BankAccounts`, `BankEntries`, `BranchTransfers` (unique `Number` TR-YYYY-00001), `SupplierPaymentAllocations`
  (unique payment + bill).
- `SupplierPayments`: `+BranchId, BankAccountId`; `SupplierInvoiceId` moved into allocations (data copied in `Up`).
- `Expenses`: `+BankAccountId`. `CashMovements`: `+BranchTransferId`; new kinds TransferOut, TransferIn, BankWithdrawal.

## API
| Method | Path | Who |
|--------|------|-----|
| GET / POST / PUT | `/api/bank-accounts`, `/{id}` | list: Manager, Admin; create, edit: Admin |
| GET / POST | `/api/bank-accounts/{id}/entries` (book with month in/out; manual entry) | Manager, Admin |
| GET / POST | `/api/branch-transfers`, `/{id}` | Manager, Admin |
| GET | `/api/branch-transfers/position`, `/destinations` | Manager, Admin |
| POST | `/api/branch-transfers/{id}/approve`, `/reject` | Admin |
| POST | `/api/branch-transfers/{id}/cancel` | creator or Admin |
| POST / GET | `/api/supplier-payments`, `/{id}` | Manager, Admin |
| GET | `/api/suppliers/{id}/statement` (balance by branch, open bills, last 50 payments) | Manager, Admin |
| GET | `/api/stock/outlook?branchId=` | all roles with branch access |

`POST /api/cash/deposits` now needs `bankAccountId`; expenses paid from Bank need `bankAccountId`.

## Screens
- `features/treasury/money`: Money and transfers (cash, bank and total per branch; who owes whom; transfers with
  approve, reject, withdraw; new transfer sheet). `bank`: Bank book per account. `supplier-statement`: per supplier.
  `pay-supplier`: sheet used from Payables and the statement ("fill oldest bills first", one row per bill).
- Changed: Payables (Pay supplier), Suppliers (name links to statement), Cash (deposit picks an account), Expenses
  (bank account when paid from Bank), Tanks (days to reorder, days to empty). Nav: Money, Bank.

## Verification
- `dotnet test`: 72 pass, 1 skipped. New `Phase10TreasuryTests.cs` (4 tests): bank accounts and book; one payment over
  two branches' bills with the automatic transfer; manager transfer approve, reject, cancel, owner transfer, position;
  days left. Phases 4, 6, 7 tests updated for bank accounts.
- Web: `payment-math.spec.ts` (oldest-first spread, owed by others). axe (WCAG 2 A/AA) clean on the new screens in
  English and Arabic.
- The migration was checked with `dotnet ef migrations script`, not yet run on SQL Server. Sqlite demo DBs must be
  deleted and recreated.
