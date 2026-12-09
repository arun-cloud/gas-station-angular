# Decisions and defaults

Arun asked for the whole build to run without stopping for approvals, with sensible defaults recorded here.
Each line can be changed later; the "why" says what to weigh if you do.

| # | Decision | Why |
|---|----------|-----|
| 1 | .NET 10 LTS, not .NET 11 | .NET 11 is a short-term release; 10 is supported until Nov 2028. |
| 2 | Four projects (Domain, Application, Infrastructure, Api) | Matches brief rule 10: integrations, repositories, services, validation and UI kept apart. |
| 3 | Services use `IAppDbContext` instead of a repository per entity | EF Core's DbContext already is a unit of work and repository; an extra layer would only forward calls. |
| 4 | One company, many branches | The reference app and the brief describe one operator with several stations. |
| 5 | Roles: Admin, Manager, Cashier | Same as the Next.js app. Admin sees all branches; others only assigned branches. |
| 6 | Self-registration creates a pending account; an admin approves it and picks role and branches | Same flow as the Next.js app. |
| 7 | JWT access token (15 min) in memory, rotating refresh token (7 days) in localStorage, only its SHA-256 hash in the DB | Works across origins without cookies. Reuse of an old refresh token revokes all sessions for that user. If the web and API share one domain in production, moving the refresh token to an httpOnly cookie is a small change. |
| 8 | Lockout after 5 failed sign-ins for 10 minutes, plus 20 auth requests per minute per IP | Basic brute-force protection. |
| 9 | Settings stored per company: VAT 15%, prices include VAT, SAR, Arabic, Asia/Riyadh, cut-off 00:00, 2 money and 3 litre decimals | Saudi defaults. |
| 10 | Business day = local date, minus one day before the cut-off time | A shift that runs past midnight stays in one business day when the cut-off is e.g. 04:00. |
| 11 | Reference data ("Lists") holds fuel types, payment methods, expense categories, units | Codes of system lists are fixed because the app refers to them. |
| 12 | Runtime `config.json` for the web app's API URL | One build for every environment (brief rule 13). |
| 13 | SQLite demo mode in the API | Lets the app run without SQL Server for a quick look; tests use the same idea. Not for production. |
| 14 | Arabic is the default UI language | Saudi users; each user can switch, and the choice is remembered per device. |
| 15 | No UI component library | Keeps the distinct look and a small bundle (about 80 kB gzipped first load). |
| 16 | Fuels are their own table (`FuelProducts`), not a reference list | Tanks, nozzles and prices need a real foreign key and a nozzle colour. The `FUEL_TYPE` reference list from Phase 1 was dropped. |
| 17 | A nozzle draws from one tank; its fuel is the tank's fuel | Prevents a nozzle and its tank disagreeing about the fuel. Moving a nozzle to another tank changes its fuel. |
| 18 | Tank `CurrentLevel` is book stock | Opening level when the tank is added, then deliveries and sales move it; dips (Phase 5) record the physical level and the gap. |
| 19 | Prices are append-only, per branch, with `EffectiveFrom` | Sales always find the price that applied at the time. Only prices that have not started yet can be cancelled. One change can target several branches. |
| 20 | Calibration tolerance 0.5% and interval 180 days, both editable in Settings | Common practice for retail meters. Confirm the figures with your SASO / metrology inspector. A failed test marks the nozzle overdue until a passing test is recorded. |
| 21 | Latin digits in both languages | Matches the sign typeface and what staff type; dates and figures read the same on every screen. |
| 22 | Sales are entered in the app, one invoice per sale | Loyverse was dropped. A cashier picks pump and fuel, enters money or litres, and records the sale. The API accepts up to 10 lines per invoice; the till screen uses one (one car, one nozzle). |
| 23 | Retrying "record sale" never duplicates it | The browser sends a `clientReference` (UUID) per draft; `(BranchId, ClientReference)` is unique and a repeat returns the first invoice. |
| 24 | Invoice numbers `BRANCHCODE-YEAR-000001`, per branch and business-day year | Gap-free sequence row per branch and year with an optimistic concurrency token; two tills retry rather than share a number. |
| 25 | "Fill 50 SAR" charges exactly 50.00 | When the customer gives an amount, the total is the amount and litres are derived (3 decimals). When they ask for litres, the total is litres × price. VAT is split out of the total at the company rate. |
| 26 | Totals and VAT are stored on the invoice | Later price or VAT changes never alter issued invoices. |
| 27 | Voids keep the invoice, mark it Voided with a reason, and return the litres to the tank | Manager or Admin only. Voided invoices are excluded from takings but counted separately. A ZATCA credit note flow is Phase 8. |
| 28 | Invoice kind: simplified (B2C) by default, standard tax invoice when a buyer VAT number is given | Matches ZATCA. Buyer VAT number must be 15 digits starting and ending with 3; a business name is then required. |
| 29 | ZATCA phase 1 QR (TLV: seller, VAT no., time, total, VAT) on every receipt | Phase 2 e-invoicing (XML, signing, clearance) is covered in Phase 8. |
| 30 | Tank book stock may go negative | A sale is never blocked by stale stock figures; dips in Phase 5 reconcile the difference. Pumps under maintenance or offline cannot sell. |
| 31 | Receipts are always bilingual (Arabic first), 80 mm thermal layout | Saudi invoices must carry Arabic; English helps expatriate drivers. Printing hides the app chrome. |
| 32 | One open shift per branch; sales need an open shift (setting, on by default) | A branch-level shift is the unit of cash and meter accountability. A filtered unique index enforces one open shift. Turn the setting off in Settings → Tax and regional for stations that do not run shifts. |
| 33 | Opening readings default to each nozzle's last closing reading | Closing a shift writes the reading back to the nozzle, so the next shift opens where the last one closed. |
| 34 | Meter litres = closing − opening − test litres; compared with invoiced litres per nozzle | "Not invoiced" litres show fuel that left the pump without a sale. It is reported, not blocking; Phase 5 reconciliation uses it. |
| 35 | Expected drawer = float + cash sales − drops | Only the `CASH` payment method (system code in the PAYMENT_METHOD list) counts toward the drawer; card and transfer payments settle through the bank. |
| 36 | Cash difference above a tolerance (default 5.00) needs a note to close | Small coin differences pass; larger ones are explained on record. Tolerance is a company setting. |
| 37 | The safe is a signed ledger per branch | Float issued (−), drops (+), shift handover of counted cash (+), bank deposits (−), manager adjustments (±, reason required). A deposit cannot exceed the balance. Cashiers do not see the cash office. |
| 38 | A fault can take a pump out of service | The pump is set to Maintenance on report and back to Idle when the last such fault is resolved; the till refuses sales on it meanwhile. Resolving needs a repair description. |
| 39 | Refresh tokens have a 30-second reuse grace, and their own rate limit | A reload during a token refresh no longer signs the user out; reuse after the window still revokes every session of that user (`Jwt__RefreshReuseGraceSeconds`). Sign-in and registration stay at 20 per minute per IP; refresh allows 300, since tills share a station IP (`RateLimits__SignInPerMinute`, `RateLimits__RefreshPerMinute`). |
| 40 | Fuel deliveries are received in Phase 5, not Phase 6 | Wet stock cannot be reconciled without them. Phase 6 links each delivery to a supplier and purchase order. |
| 41 | A dip records the book level at the moment it was measured | A dip entered later is compared with the book as it stood then (book now minus sales plus voids since). The tank's book only changes if a manager ticks "reset the book to this dip". |
| 42 | Deliveries: unique note number per branch, received litres may exceed capacity by at most 2% | The note number stops a delivery being entered twice. 2% allows for temperature and gauge error; anything larger is refused as a typing mistake. Only Manager and Admin receive deliveries. |
| 43 | Wet stock runs dip to dip | Expected = opening dip + received − sold litres (by sale time, voids excluded). Variance = closing dip − expected. A day shows every period that ends in it. |
| 44 | Wet stock tolerance 0.5% of litres sold, editable in Settings | A gap inside the tolerance is "within tolerance"; outside it is a loss or a gain. Water bottoms are shown but not subtracted. |
| 45 | Closing a business day locks it | After close, sales, voids and new shifts for that day are refused. Every shift of the day must be closed first. The current day can be closed (stations that shut before the cut-off); a future day cannot. A close cannot be undone in the app. |
| 46 | Close-out checks warn but do not block | Unbilled litres over 1 L, cash difference over the shift tolerance × closed shifts, and wet stock flags ask for a note; only open shifts block the close. |
| 47 | Suppliers are shared by all branches; orders, bills, payments and expenses belong to one branch | One supplier record per company; each branch keeps its own payables. A supplier's "owed" figure covers the branches the user can see. |
| 48 | Purchasing, payables and expenses are for Manager and Admin only | Cashiers never see costs or supplier balances. |
| 49 | Purchase orders are fuel only, one line per fuel, priced before VAT | Numbers `PO-BRANCHCODE-YEAR-0001` per branch. VAT at the company rate is added to the order total. |
| 50 | A delivery can be received against an open order; 98% of a line counts as received | The delivery takes the order's supplier and line price. An order still short can be closed with what arrived; only an order with nothing received can be cancelled. |
| 51 | Supplier invoices: number unique per supplier; due date defaults to invoice date + the supplier's terms | Payments are recorded against one invoice and cannot exceed what is left. Only unpaid invoices can be cancelled. |
| 52 | Cash paid to suppliers and expenses paid from the safe are written to the safe ledger | Kinds `SupplierPayment` and `Expense`. Both are refused when the safe holds less. Voiding a safe-paid expense puts the cash back as a new ledger line. |
| 53 | Expenses are entered as the receipt total with its VAT | Net = total − VAT. Categories come from the "Expense categories" list in Settings. Expenses are not locked by day close. |
| 54 | Audit trail is written by an EF Core save interceptor in the same transaction as the change | Covers every create, update and delete of business records and users, plus sign-ins and failed sign-ins. Sales, sale payments, cash movements, meter readings and supplier payments are not logged on creation (they carry who and when themselves); later changes to them, such as a void, are. A tank whose only change is its book level is skipped. Stamp fields are left out; password hashes, security stamps and token hashes show as •••. Values are cut at 200 characters. Admins only. |
| 55 | Alerts come from a background scan, not from each write | Every 5 minutes (`Notifications__ScanMinutes`, can be turned off with `Notifications__ScanEnabled=false`) each active branch is checked; managers can also run "Check now". An alert has a stable key, so a scan updates it instead of duplicating it, and resolves it once the condition clears. A condition that comes back after clearing shows as unread again. |
| 56 | Alert rules | Low tank: at or below the tank's minimum (urgent at half of it). Cash variance: shifts closed in the last 7 days beyond the cash tolerance. Stock variance: dip periods in the last 7 days outside the wet stock tolerance (urgent at 4× it). Overdue bill: past due (urgent after 30 days). Calibration: overdue or failed last check (meters never calibrated are listed on the Calibration page instead). Pump fault: open faults that are High or put a pump out of service. Cashiers see low tank and pump fault alerts only. No "sync failed" alert: Loyverse was dropped. |
| 57 | Read state is per user | A read row per user and alert. The top-bar bell polls the unread count every 60 seconds and turns red when any unread alert is urgent. |
| 58 | Fuel cost for the margin report is the litre-weighted average delivery unit cost over the report range plus the 90 days before it | Deliveries without a unit cost are ignored. If any fuel sold has no cost, its row shows "—" and the margin totals are not worked out rather than shown too high. Expenses are taken net of VAT. |
| 59 | The VAT report is a working summary, not a filed return | Output VAT from non-voided sale invoices by business day; input VAT from non-cancelled supplier bills (invoice date) and non-voided expenses (expense date). |
| 60 | Reports are limited to one year per request; CSV export is done in the browser | CSV is UTF-8 with a byte-order mark (Excel shows Arabic correctly), plain unformatted numbers, and text starting with = + - @ is prefixed with a quote so it cannot run as a formula. |
| 61 | Charts are drawn with plain HTML and CSS, no chart library | One series, columns at most 24px wide with rounded tops, hairline gridlines at round values, today in amber, a tooltip on hover and keyboard focus, and a table with the same numbers below. Time runs left to right in Arabic too, matching the Latin digits used throughout. |
