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
