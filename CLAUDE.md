# Forecourt (gas station management)

Multi-branch gas station operations for Saudi Arabia, with ZATCA phase 1 and 2 e-invoicing. Arabic and English, RTL by default.
`api/`: .NET 10, EF Core 10, SQL Server, Identity + JWT. `web/`: Angular 22 (standalone components, signals), SCSS, no UI kit.

## Start of every thread
1. Read `docs/PLAN.md`: module status and which files belong to which module.
2. Read only the phase doc section for the module you are working on (`docs/phases/PHASE-N.md`). Don't read the other phase docs.
3. One module per thread. When the module is done, run `/handoff` and stop. The next module gets a new thread.

## Checks (quiet output, full log in `.logs/`)
```bash
scripts/check.sh web     # ng build (strict) + vitest, prints errors only
scripts/check.sh api     # dotnet build + dotnet test, prints failures only
scripts/check.sh all
```
Never run `ng build`, `ng test` or `dotnet test` raw; their logs fill the context. If you need more detail, grep `.logs/<name>.log`.
To keep check output out of this thread entirely, delegate to the `verifier` agent.

## Files you must not read whole (grep them, or read with offset/limit)
| File | Size | Do this instead |
|------|------|-----------------|
| `web/src/app/core/i18n/en.ts`, `ar.ts` | ~105 KB | `grep -n "'module\.` to find keys; add new keys next to that module's block in BOTH files |
| `web/src/app/core/api/models.ts` | ~22 KB | `grep -n "interface Name"` and read that range |
| `api/.../Persistence/Migrations/*.Designer.cs`, `AppDbContextModelSnapshot.cs` | ~100 KB each | Never open. Look at entity classes and `Persistence/Configurations/` instead |
| `docs/DECISIONS.md` | ~21 KB | `grep -n "keyword"`; rows are numbered, cite them as `D-<n>` |
| `web/package-lock.json` | 264 KB | Never open |
| `api/tests/GasStation.Tests/Phase9ZatcaTests.cs`, `SalesService.cs`, `ShiftService.cs` | 14–25 KB | Grep for the method, then read that range |

## Layout
```
api/src/GasStation.Domain          entities, enums (no dependencies)
api/src/GasStation.Application     <Module>/ services, DTOs, FluentValidation validators
api/src/GasStation.Infrastructure  DbContext, Configurations/, Migrations/, Identity, Zatca/
api/src/GasStation.Api             Controllers/, auth policies, Program.cs
api/tests/GasStation.Tests         PhaseNTests.cs, integration tests through HTTP (SQLite in memory)
web/src/app/core                   api/ (api.service, models), auth/, i18n/ (en, ar), state/
web/src/app/shared/ui              page header, state views, side sheet, field errors, toast
web/src/app/features/<area>        one folder per screen area: <x>.ts/.html/.scss, <x>-api.ts
```

## Conventions (don't break these)
- Errors are RFC 7807 problem JSON with `code`, plus an `errors` map per field for validation.
- Business tables carry `CreatedAt/UpdatedAt/CreatedBy/UpdatedBy`, stamped by `AuditableEntityInterceptor`. Don't set them by hand.
- Branch access: services call `IBranchAccessService` before they read or write branch data. Admin sees every branch; Manager and Cashier see only assigned branches.
- Money and quantities are `decimal` / `decimal(18,3)`, never floating point. This applies on the web side too (see `sale-math.ts`).
- Every UI string goes through i18n with keys in both `en.ts` and `ar.ts`; the compiler enforces it. Layout must work RTL.
- No secrets in the repo. Configuration comes from environment variables (`.env.example`).
- New migration: `cd api && dotnet ef migrations add <Name> -p src/GasStation.Infrastructure -o Persistence/Migrations`.
- Copy the nearest existing module's pattern (service + validator + controller + PhaseNTests, feature folder + `-api.ts`) rather than inventing a new one.

## Working cheaply
- Point to exact files. To find something, use `grep -rn` or the `scout` agent; don't open files speculatively.
- Hand routine, well-specified code (CRUD endpoints, list/form screens, i18n keys, tests that follow an existing pattern) to the `builder` agent with a precise spec. Keep architecture, ZATCA signing/XML and hard bugs in the main thread.
- Edit with small targeted edits. Don't rewrite whole files.
- Keep answers and plans short. Don't paste code back into chat after writing it.
