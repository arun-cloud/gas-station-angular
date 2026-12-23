# Build plan and module index

Each thread reads this file, then only its own module's phase doc. Update the module's row and "Next" with `/handoff`.
Status: Done · In progress · Next · Later

| Module | Status | Phase doc | API (Application/ · Controller) | Web (features/) | Tests |
|--------|--------|-----------|----------------------------------|-----------------|-------|
| Foundation: auth, users, branches, company, settings, lists | Done | PHASE-1 | Auth, Users, Branches, Companies, ReferenceData · Auth, Users, Branches, Company, ReferenceData | auth, users, branches, settings | Phase1Tests |
| Forecourt: tanks, pumps, nozzles, prices, calibration | Done | PHASE-2 | Equipment, Pricing, Calibration · Equipment, Pricing | station, prices, calibration | Phase2Tests |
| Sales and invoices | Done | PHASE-3 | Sales · Sales | sales | Phase3Tests |
| Shifts, readings, cash, fault log | Done | PHASE-4 | Shifts, Cash, Maintenance · Operations | shift, cash, maintenance | Phase4Tests |
| Dips, deliveries, wet stock, day close | Done | PHASE-5 | Stock, Reconciliation · Stock | stock, reconciliation | Phase5Tests |
| Suppliers, POs, supplier invoices, payments, expenses | Done | PHASE-6 | Purchasing · Purchasing | purchasing | Phase6Tests |
| Reports, audit log, dashboards, alerts | Done | PHASE-7 | Insights · Insights | dashboard, insights | Phase7Tests |
| ZATCA monitoring, production hardening | Done | PHASE-8 | Zatca · Zatca | zatca | Phase8Tests |
| ZATCA phase 2 (Fatoora reporting, clearance) | Done | PHASE-9, ZATCA-PHASE-2.md | Zatca/Phase2 · ZatcaPhase2 | zatca | Phase9ZatcaTests, ZatcaSandboxTests |
| Bank book, supplier payments across bills, branch transfers, days left | Done | PHASE-10 | Treasury, Purchasing (SupplierPaymentService), Stock (outlook) · Treasury, Purchasing, Stock | treasury, purchasing, cash, stock | Phase10TreasuryTests |
| Shift totals from pump meters, daily report | Done | PHASE-11 | Shifts, Sales (MeterSalesQueries), Insights (DailyReportService) · Operations, Insights | shift, insights, branches | Phase11ShiftTotalsTests |
| Fuel order suggestion, morning report email and PDF | Done | PHASE-12 | Automation, Stock (TankPace) · Automation, Infrastructure/Reports, Api/Jobs | automation, insights, purchasing | Phase12AutomationTests |

## Next
- Nothing in progress. Deferred by Arun on 2026-12-17: a shortage-per-attendant report.
- After Phase 12: the same morning report by WhatsApp (needs a business account and an approved template).
- Small follow-ups from Phase 10: void a supplier payment (D-91); bank or card statement import (D-90).
- After Phase 11, not started, ask Arun first: fuel transfers between branches in litres; monthly profit; shortages per shift; correcting a closed shift (D-101).

## Later
- (add modules here as one line each; write the phase doc only when the module starts)

## Rules for a module thread
1. Spec first: the phase doc section for the module, ≤ 1 page. If it's missing, write it before any code.
2. Build API → tests → web → i18n, using the nearest existing module as the pattern.
3. `scripts/check.sh all` must pass (or run it through the `verifier` agent).
4. `/handoff`: update this table and "Next", commit, stop.
