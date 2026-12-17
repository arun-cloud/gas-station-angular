---
description: Start a new thread on one module with minimal context
argument-hint: <module name, e.g. "bank book and branch transfers">
---
Module: $ARGUMENTS

1. Read `docs/PLAN.md`. Find this module's row: phase doc, API folder, web folder, tests.
2. Read only that module's phase doc. If it doesn't exist, write it first (≤ 1 page: objective, DB changes, API table, screens, tests) and show me a 5-line summary before coding.
3. Use `grep` or the `scout` agent to find the nearest existing module to copy. Don't read other modules' files whole.
4. Plan in ≤ 10 lines, then build: domain/migration → service + validator → controller → tests → web feature → i18n (en + ar).
5. Delegate routine pieces to `builder` with an exact spec. Run checks through `verifier`.
6. When everything passes, run `/handoff`.
