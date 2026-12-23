# Operations runbook

For a single server running `compose.yaml` (SQL Server, API, web). Commands run from the repository root.

## First deploy
1. Install Docker Engine with the Compose plugin. Open only the web port (and 443 on your TLS proxy).
2. `cp .env.example .env` and set at least:
   - `MSSQL_SA_PASSWORD`: 12+ characters with upper, lower, digit and symbol.
   - `JWT_KEY`: `openssl rand -base64 48`. The API will not start in Production with a short or example key.
   - `CORS_ALLOWED_ORIGIN`: the exact address people open, e.g. `https://station.example.com`.
   - `SEED_ADMIN_EMAIL` and `SEED_ADMIN_PASSWORD` for the first admin. Change the password after first sign-in.
3. `docker compose up -d --build`, then `docker compose ps` until all three services are `healthy`.
4. Put a TLS-terminating proxy (Caddy, nginx, a cloud load balancer) in front of `WEB_PORT`, then set
   `ENABLE_HSTS=true` and `docker compose up -d web`.
5. Sign in, fill in company details (Settings > Company: Arabic name, VAT number, CR, address), then check
   Office > E-invoicing shows every seller check passing.

## Updating
```bash
git pull
docker compose up -d --build
```
The API applies new EF Core migrations on start (`Database__MigrateOnStartup`). Take a backup first.
To review a migration before it runs: `cd api && dotnet ef migrations script --idempotent -p src/GasStation.Infrastructure -s src/GasStation.Api`.

## Backups
The `./backups` folder on the host is mounted into the SQL Server container.
```bash
# Full backup (run daily, e.g. from cron, and copy the file off the server)
docker compose exec db /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C \
  -Q "BACKUP DATABASE [GasStation] TO DISK = N'/var/opt/mssql/backups/gasstation-$(date +%F).bak' WITH INIT, COMPRESSION, CHECKSUM"
```
Keep at least 30 days, and keep invoices for the period ZATCA requires (6 years at the time of writing).

## Restore
```bash
docker compose stop api
docker compose exec db /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C \
  -Q "RESTORE DATABASE [GasStation] FROM DISK = N'/var/opt/mssql/backups/gasstation-YYYY-MM-DD.bak' WITH REPLACE"
docker compose start api
```
After a restore, open Office > E-invoicing for each branch: the numbering and hash chain checks confirm the invoices
came back intact.

## Health and logs
| Check | Meaning |
|-------|---------|
| `GET /health/live` | The API process answers. |
| `GET /health/ready` (also `/health`) | The API can reach the database. Used by the compose health check. |

Logs are JSON on stdout in Production (`docker compose logs -f api`), rotated by Docker at 10 MB × 5 files.
Sign-ins, failed sign-ins and every change to records are also in Admin > Audit log.

## Rotating the JWT key
Set a new `JWT_KEY` in `.env` and `docker compose up -d api`. Everyone has to sign in again; nothing else changes.

## Alerts
The API checks every active branch every `NOTIFICATIONS_SCAN_MINUTES` (default 5). If alerts stop appearing, check
`docker compose logs api | grep NotificationScanner`.

## ZATCA phase 2
Setup, onboarding, renewal and troubleshooting are in `docs/ZATCA-PHASE-2.md`. In short:
- `ZATCA_KEY_ENCRYPTION_KEY` encrypts the branch keys and certificates stored in the database. Back it up with the
  database backups but **separately** from them; without it the stored keys cannot be read.
- The API must reach `https://gw-fatoora.zatca.gov.sa` (outbound HTTPS). If documents stay *Waiting*, check
  `docker compose logs api | grep -i zatca`.
- Certificates expire; the E-invoicing page warns 30 days ahead and an admin renews them on `/zatca/setup`.

## Morning report email
1. Set `EMAIL_HOST`, `EMAIL_PORT`, `EMAIL_USERNAME`, `EMAIL_PASSWORD` and `EMAIL_FROM` in `.env`, then restart the api.
   Many providers, Gmail included, need an app password here. Locally use User Secrets: `Email:Host`, `Email:Password`, ...
2. In the app, Settings, Automation: enter the addresses, save, then "Send a test email".
3. Turn on "Send every day". If a send fails, the reason is shown on the same page and it is tried again.

## Security checklist
- `.env` is not in git and is readable only by the deploy user (`chmod 600 .env`).
- SQL Server is not published on the host; only the API container reaches it.
- The API sends `nosniff`, `DENY` framing, a `default-src 'none'` CSP and `no-store` on every `/api` response; the
  web container sends a strict CSP (scripts only from the site itself) and HSTS when enabled.
- Sign-in and registration are rate limited per client address (`RateLimits__SignInPerMinute`).
- Request bodies are limited to 1 MB (API and nginx).
