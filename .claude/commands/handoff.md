---
description: Close out the current module so the next thread can start fresh
---
1. Run `scripts/check.sh all` (or ask the `verifier` agent). Don't hand off with failures. List them instead.
2. Update the module's phase doc if the API, DB or screens differ from what it says (keep it ≤ 1 page).
3. Update `docs/PLAN.md`: set this module's status, and write "Next" as ≤ 5 lines with what is left and any decisions the next thread must know.
4. If you made a non-obvious default, add one numbered row to `docs/DECISIONS.md`.
5. Commit with a short message.
6. Reply in ≤ 6 lines: what was done, check result, and the exact `/start-module ...` line for the next thread. Then stop. Don't start the next module here.
