# Phase 9: ZATCA phase 2 (Fatoora reporting and clearance)

## Objective
Connect each branch to ZATCA's Fatoora platform: onboard a signing unit per branch with an OTP, sign every sale as
UBL 2.1 XML with the cryptographic stamp and phase 2 QR code, report simplified invoices, clear standard invoices,
turn voids into credit notes, retry what could not be sent, and show it all on the E-invoicing monitor.

## Assumptions
- `docs/DECISIONS.md` rows 63 and 69 to 80.
- Arun has no ZATCA onboarding yet. Everything was built and tested against ZATCA's public developer-portal sandbox;
  real onboarding is an admin step on `/zatca/setup` (`docs/ZATCA-PHASE-2.md`).
- Endpoints, headers, CSR fields, hashing, signing and QR tags follow ZATCA's developer portal, the SDK's sample
  documents and the XML implementation and security features standards, and were checked against the live sandbox.

## Architecture and flow
- **Onboarding** (`ZatcaOnboardingService`, admin): Start → key pair + CSR (`ZatcaCrypto`, BouncyCastle secp256k1) →
  `POST compliance` with the OTP (compliance CSID) → six compliance documents to `POST compliance/invoices` with a
  chained PIH → `POST production/csids` → Active. Each step is saved, so a failure can be resumed. Renew uses
  `PATCH production/csids` with a new OTP. Private keys and secrets are encrypted with `SecretProtector` (AES-GCM).
- **Issuing** (`ZatcaInvoiceIssuer`): inside `SalesService.CreateAsync`'s save, the branch's Active unit builds the
  UBL (`ZatcaUbl`), signs it (`ZatcaCrypto.Sign`: invoice hash, ECDSA signature, XAdES signed properties, QR), bumps
  the unit's ICV and PIH and adds a Pending `ZatcaDocument`. `VoidAsync` does the same for a credit note.
- **Sending** (`ZatcaSubmissionWorker` → `ZatcaDocumentService.SubmitDueAsync`): due documents, oldest counter first;
  simplified to `invoices/reporting/single`, standard to `invoices/clearance/single` (`ZatcaGateway`, typed
  HttpClient). Results map to Reported, Cleared, AcceptedWithWarnings, Rejected or a later retry.
- **Monitor**: `ZatcaMonitorService` adds the national address, onboarding, not-signed, pending, rejected and warnings
  checks and a phase 2 summary. Failing checks raise alerts through the existing scan.

## Database changes (migration `Phase9ZatcaPhase2`)
- New `ZatcaDevices` (unit per branch: environment, status, CSR, encrypted key and CSID secrets, request ids,
  certificate expiry, `LastIcv`, `LastInvoiceHash`, `LastError`, concurrency `Version`).
- New `ZatcaDocuments` (sale, type, kind, number, UUID, ICV, hashes, XML, QR, status, attempts, next attempt, last HTTP
  status, ZATCA messages). Unique `(DeviceId, Icv)`, `(SaleInvoiceId, Type)`, `Uuid`.
- `Branches`: `BuildingNumber`, `District`, `PostalCode`.
- `SaleInvoices`: `CustomerStreet`, `CustomerBuildingNumber`, `CustomerDistrict`, `CustomerCity`, `CustomerPostalCode`.

## API
| Method | Path | Who |
|--------|------|-----|
| GET | `/api/zatca/units` (setup: environment, key status, branches and units) | Admin |
| POST | `/api/zatca/units` `{ branchId }` | Admin |
| POST | `/api/zatca/units/{id}/onboard` `{ otp }` | Admin |
| POST | `/api/zatca/units/{id}/renew` `{ otp }` | Admin |
| POST | `/api/zatca/units/{id}/retire` | Admin |
| GET | `/api/zatca/documents?branchId=&status=&from=&to=&page=` | Manager, Admin |
| GET | `/api/zatca/documents/{id}/xml` | Manager, Admin |
| POST | `/api/zatca/documents/{id}/retry` | Manager, Admin |

`POST /api/sales` takes an optional `customerAddress`; `GET /api/sales/{id}` returns it and `eInvoice` (status,
counter, QR, credit note status). Branch create/update take `buildingNumber`, `district`, `postalCode`.

## Files
- Domain: `Entities/Zatca.cs`; `Branch.cs`, `Sales.cs` (address fields).
- Application: `Zatca/Phase2/*` (models, contracts, model factory, issuer, onboarding, documents);
  `Zatca/ZatcaContracts.cs` (options, phase 2 summary), `ZatcaMonitorService.cs`, `Sales/*`, `Branches/*`.
- Infrastructure: `Zatca/ZatcaUbl.cs`, `ZatcaCrypto.cs`, `ZatcaGateway.cs`, `SecretProtector.cs`;
  `Persistence/Configurations/ZatcaConfigurations.cs`; migration.
- Api: `Controllers/ZatcaPhase2Controller.cs`, `Jobs/ZatcaSubmissionWorker.cs`, `Program.cs` (worker, OpenAPI
  Bearer scheme, Scalar in Development), `Infrastructure/SecurityHeaders.cs` (start-up checks, no CSP on `/scalar`).
- Web: `features/zatca/zatca-setup.*` (new onboarding page), `zatca-api.ts`, `zatca.*` (phase 2 panel and document
  list), `zatca-text.ts`; branch national address; buyer address on new sale; e-invoice status and cleared QR on the
  invoice; `en.ts`/`ar.ts`.

## Commands
```bash
cd api
dotnet tool restore
dotnet ef database update -p src/GasStation.Infrastructure -s src/GasStation.Api   # or let the API migrate on start
dotnet test                                                    # sandbox test skipped
ZATCA_SANDBOX=1 dotnet test --filter ZatcaSandboxTests          # live run against ZATCA's sandbox
cd ../web && npx ng test --watch=false && npx ng build
```
Settings and User Secrets keys: `docs/ZATCA-PHASE-2.md` section 2.

## Verification
- `dotnet test`: 68 pass, 1 skipped (the live sandbox test). New: 13 tests in `Phase9ZatcaTests.cs` against a fake
  gateway that checks every hash and signature it receives (CSR fields, signature and signed-properties verification,
  QR tags, credit notes, AES-GCM tampering, payment means, onboarding, one chain across sales and voids, clearance,
  retries and rejections, no active unit, permissions, phase 2 off).
- `ZATCA_SANDBOX=1`: onboarding with OTP 123345, all six compliance documents accepted without warnings, production
  CSID issued, a simplified invoice REPORTED, a standard invoice CLEARED with ZATCA's QR, a credit note reported.
  Tampering with the body gave ZATCA's invalid-hash error; tampering with the signature gave the QR mismatch error.
- `ng test`: 22 pass. `ng build` passes. Onboarding page and monitor checked in Arabic in the browser against the
  SQLite demo API.
- Not done here: Simulation or Production onboarding (needs Arun's Fatoora access), `docker compose up` (no Docker
  daemon in the build environment).

## Acceptance criteria
- [x] With `Zatca:Phase2Enabled` false nothing is signed or sent and the app behaves as before.
- [x] An admin can onboard a branch with an OTP from `/zatca/setup`, resume after a failure, renew and retire.
- [x] Every sale at an Active branch is signed in one unbroken ICV/PIH chain; voids become credit notes.
- [x] Simplified invoices are reported and standard invoices cleared; failures are retried, rejections are final and
      shown with ZATCA's messages.
- [x] Private keys and CSID secrets never reach the browser, git or logs, and are encrypted at rest.
- [x] Managers see unit status, counts and every document on the monitor in Arabic and English.
