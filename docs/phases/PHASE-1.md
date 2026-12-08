# Phase 1: foundation, auth, database

## Objective
A running API and web app with sign-in, user approval, branch access by role, company details, tax and regional
settings, and editable lists.

## Assumptions
See `docs/DECISIONS.md` rows 1 to 15.

## Architecture and flow
- Sign in: `POST /api/auth/login` → access token + refresh token. The web app keeps the access token in memory and
  retries any 401 once after `POST /api/auth/refresh`.
- Every request passes `ValidationFilter` (FluentValidation) then the service. Services throw typed exceptions that
  `AppExceptionHandler` turns into problem JSON.
- `AuditableEntityInterceptor` stamps audit fields on save from the signed-in user.
- `BranchAccessService` decides which branches the current user can touch.

## Database changes (migration `InitialFoundation`)
- Identity tables (`AspNetUsers` with `FullName`, `Role`, `Status`, audit columns).
- `Companies` (unique VAT number), `CompanySettings` (one per company), `Branches` (unique code),
  `UserBranches` (user ↔ branch), `ReferenceDataCategories` (unique code), `ReferenceDataValues` (unique per category),
  `RefreshTokens` (unique hash).

## API
| Method | Path | Who |
|--------|------|-----|
| POST | `/api/auth/register`, `/login`, `/refresh`, `/logout` | anyone |
| GET | `/api/auth/me` | signed in |
| GET/POST/PUT | `/api/users`, `/api/users/{id}`, `/approve`, `/status` | Admin |
| GET | `/api/branches`, `/api/branches/{id}` | signed in (own branches) |
| POST/PUT | `/api/branches`, `/{id}`, `/{id}/active` | Admin |
| GET | `/api/company`, `/api/company/settings` | signed in |
| PUT | `/api/company`, `/api/company/settings` | Admin |
| GET | `/api/reference-data/{code}/values` | signed in |
| GET/POST/PUT | `/api/reference-data/...` | Admin, Manager |
| GET | `/health` | anyone |

## Screens
Sign in, request access, Today, Users (filter, approve, edit, disable), Branches, Settings → Company,
Tax and regional, Lists.

## Commands
See the README: `docker compose up --build`, or `dotnet run` + `npm start`; `dotnet test`; `npx ng test`.

## Verification
- `dotnet test`: 9 integration tests pass (login, bad password 401, field errors 400, register → approve → branch
  access, cashier blocked from admin endpoints and other branches, VAT settings save, refresh-token rotation and
  reuse rejection, duplicate branch code 409, audit fields).
- `npx ng build` (strict templates) and `npx ng test` (business-day rules) pass.
- Every screen checked in a browser in Arabic and English, desktop and phone width; axe-core reports no WCAG AA issues.

## Acceptance criteria
- [x] Admin can sign in, approve a pending user and give them branch access.
- [x] A cashier cannot open admin pages or another branch's data.
- [x] VAT and regional settings save and are used by the app.
- [x] Builds and tests pass.
- [ ] Migration applied to a real SQL Server (do this on first `docker compose up`; the build machine had none).
