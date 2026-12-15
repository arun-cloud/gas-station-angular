# ZATCA phase 2 (Fatoora): setup and onboarding

Phase 2 signs every sale as a UBL 2.1 XML document and sends it to ZATCA's Fatoora platform: simplified invoices
are **reported** (within 24 hours), standard (B2B) invoices are **cleared** before the buyer gets them. Voids become
credit notes. Decisions behind this are in `docs/DECISIONS.md` rows 63 and 69 to 80.

Nothing changes until you switch it on. With `Zatca:Phase2Enabled` false the app works exactly as in phase 1.

## 1. What stays secret, and where

| Secret | Where it lives | Never in |
|--------|----------------|----------|
| `Zatca:KeyEncryptionKey` (Base64 of 32 bytes) | .NET User Secrets (local), `ZATCA_KEY_ENCRYPTION_KEY` in `.env` (Docker) | appsettings, git, the browser |
| Each branch's private key | Database, encrypted with AES-256-GCM under the key above | API responses, logs |
| Compliance and production CSID secrets | Database, encrypted the same way | API responses, logs |

**Keep a safe copy of the key encryption key** (a password manager or the server's secret store). If it is lost,
the stored keys cannot be read and every branch must be onboarded again.

## 2. Settings

| Setting | Values | Default |
|---------|--------|---------|
| `Zatca:Phase2Enabled` | `true` signs and sends sales at branches with an Active unit | `false` |
| `Zatca:Environment` | `Sandbox` (developer portal, fake data), `Simulation` (your real company, test platform), `Production` | `None` |
| `Zatca:KeyEncryptionKey` | Base64 of 32 random bytes | none (required for onboarding) |
| `Zatca:InvoiceTypes` | `1100` standard and simplified, `0100` simplified only | `1100` |
| `Zatca:SubmitEnabled` | Background sender on or off | `true` |
| `Zatca:SubmitIntervalSeconds` | How often the sender looks for due documents | `30` |
| `Zatca:SubmitBatchSize`, `Zatca:HttpTimeoutSeconds` | Tuning | `50`, `30` |
| `Zatca:BaseUrl` | Override the Fatoora URL (a corporate proxy). Leave empty | empty |

### Local (Visual Studio, User Secrets)

Make a key in PowerShell:

```powershell
$b = New-Object byte[] 32; [System.Security.Cryptography.RandomNumberGenerator]::Fill($b); [Convert]::ToBase64String($b)
```

(or `openssl rand -base64 32`). Then right-click **GasStation.Api → Manage User Secrets** and add:

```json
{
  "Zatca": {
    "Environment": "Sandbox",
    "KeyEncryptionKey": "<the Base64 value from above>",
    "Phase2Enabled": false
  }
}
```

Same from a terminal: `dotnet user-secrets set "Zatca:KeyEncryptionKey" "<value>" --project src/GasStation.Api`.

### Docker (production)

In `.env`: `ZATCA_ENVIRONMENT`, `ZATCA_KEY_ENCRYPTION_KEY` and `ZATCA_PHASE2_ENABLED`; `compose.yaml` passes them
to the API as `Zatca__…`. With phase 2 on, the API refuses to start in Production if the environment name or the
key is invalid.

## 3. Before onboarding: data ZATCA needs

- **Settings → Company**: VAT number (15 digits, starts and ends with 3), commercial registration, Arabic name.
- **Branches**: street, city, and the national-address fields building number (4 digits), district, postal code.

The onboarding page lists anything missing per branch with a link to fix it.

## 4. Onboard each branch (admin, `/zatca/setup`)

1. **Create key and CSR.** The server makes the branch's key pair and certificate request.
2. **Get an OTP.**
   - Sandbox: use `123345`.
   - Simulation: <https://fatoora.zatca.gov.sa> → switch to the simulation portal → *Onboard new solution unit/device* → generate an OTP.
   - Production: the same in the production Fatoora portal.
   An OTP is valid for one hour.
3. **Enter the OTP and press Onboard.** The app gets the compliance CSID, sends ZATCA's six compliance documents
   (standard and simplified invoice, credit note and debit note), then gets the production CSID. The unit turns
   **Active**. If a step fails, the error from ZATCA is shown and **Continue onboarding** carries on from that step.
4. Repeat for each branch.
5. Set `Zatca:Phase2Enabled` to `true` and restart the API. From now on every sale at an Active branch is signed
   and sent.

Recommended order: Sandbox to try the screens → Simulation with your real company data → Production.
Changing `Zatca:Environment` means onboarding again in the new environment (old units are kept but not used).

> The developer-portal sandbox hands back the same test certificate to everyone, so its "production" certificate does
> not match your key. Reporting still works there; this is expected and does not happen in Simulation or Production.

## 5. Day to day

- **E-invoicing monitor (`/zatca`)**: per branch, the unit's state and certificate expiry, accepted / waiting /
  rejected counts and the list of documents with ZATCA's messages. *Send now* retries a waiting document; *XML*
  downloads the signed (or cleared) document.
- **Waiting** documents are retried automatically (1, 2, 5, 15, 30 minutes, then hourly). The monitor turns red after
  24 hours. Usually this means the server cannot reach `gw-fatoora.zatca.gov.sa`.
- **Rejected** documents are final at ZATCA. Read the message, fix the cause (often missing buyer data), void the sale
  (this sends a credit note) and issue a new one.
- **B2B sales** need the buyer's VAT number and national address once the branch is Active. The printed tax invoice
  shows ZATCA's QR code after clearance.

## 6. Renewing a certificate

The monitor warns 30 days before a certificate expires. On `/zatca/setup`, press **Renew certificate**, generate a
renewal OTP in the Fatoora portal and enter it. The counter and hash chain carry on.

## 7. Retiring a unit

**Retire unit** stops signing at that branch (for example a branch that closed). Documents already signed are still
sent. To use the branch again, start a new unit.

## 8. Testing against the sandbox

`cd api && ZATCA_SANDBOX=1 dotnet test --filter ZatcaSandboxTests` (PowerShell: `$env:ZATCA_SANDBOX=1`) runs the full
flow against ZATCA's public developer portal: onboarding, reporting, clearance and a credit note. It needs internet
access to `gw-fatoora.zatca.gov.sa`. Without the variable the test is skipped.

## References

- ZATCA e-invoicing developer portal and SDK: <https://sandbox.zatca.gov.sa/>
- Fatoora API base URLs: `https://gw-fatoora.zatca.gov.sa/e-invoicing/developer-portal/`, `…/simulation/`, `…/core/`
- ZATCA XML implementation standard and security features standard (from the ZATCA website, e-invoicing section).
