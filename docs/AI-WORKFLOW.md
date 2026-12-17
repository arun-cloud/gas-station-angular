# Working with Claude on this repo (token-efficient)

Most token use comes from long threads re-reading their own history (cache reads), not from writing code.
Short, focused threads give the same code for a fraction of the tokens.

## Thread layout
| Thread | Model | Lifetime |
|--------|-------|----------|
| Coordinator (optional) | Opus | Long, but only short messages: decide order, start module threads |
| Planning | Opus | Writes/updates `docs/PLAN.md` and the phase doc, then ends. No code. |
| One per module | Opus main + `builder` (Sonnet) + `scout`/`verifier` (Haiku) | Starts with `/start-module <name>`, ends with `/handoff` |
| Review (optional) | Opus | Fresh thread on the PR diff only |

## Rules of thumb
- New thread per module, and also when a thread switches topic or the context gets large. Otherwise run `/compact`.
- Start with `/start-module <module>`, not "continue the app". The thread then reads `PLAN.md` + one phase doc instead of the whole repo.
- Name exact files in requests ("edit `features/cash/cash.ts`"), not "find where…".
- Checks go through `scripts/check.sh` or the `verifier` agent; raw build/test logs never enter the thread.
- Keep Opus for architecture, ZATCA (XML, signing, hash chain, clearance), migrations design and difficult bugs. Routine CRUD, screens, i18n and pattern tests go to `builder` (Sonnet).

## Kickoff prompts
```
/start-module bank book and branch transfers
```
```
Fix: <bug>. Files: <path>, <path>. Reproduce with <test or steps>. Run verifier when done. Keep the reply short.
```
```
Review the diff of PR #<n> against CLAUDE.md conventions. Report issues only, ≤ 15 lines.
```

## Files in `.claude/`
- `agents/scout.md` (Haiku): finds code, returns paths and lines
- `agents/builder.md` (Sonnet): implements specified routine code
- `agents/verifier.md` (Haiku): runs checks, returns a short summary
- `commands/start-module.md`, `commands/handoff.md`: thread start/end routine
