# Accessibility audit: Forecourt (whole app)
**Standard:** WCAG 2.1 AA | **Date:** 2026-12-09 | **Scope:** all 26 signed-in screens plus sign-in and registration, in Arabic (RTL) and English, with seeded demo data.

## Summary
**Issues found:** 5 | **Critical:** 0 | **Major:** 3 (fixed) | **Minor:** 2 (accepted, below)

Method: axe-core (WCAG 2.0/2.1 A and AA rules) on every route in both languages and on every sheet and tab built
in phases 5 to 8; keyboard walk-through of the shell and the Today page; reflow at 320 CSS px (400% zoom);
contrast computed from the design tokens. Not done: testing with a real screen reader (VoiceOver, NVDA). Do that
before launch.

## Findings

### Perceivable
| # | Issue | WCAG | Severity | Status |
|---|-------|------|----------|--------|
| 1 | Form field borders (`--kerb` #c9cec8) were 1.6:1 against white | 1.4.11 Non-text contrast | 🟡 Major | Fixed: fields use `--kerb-strong` #7d847e (3.8:1 on white, 3.1:1 on the page colour) |
| 2 | The amber focus ring is 2.0:1 on light surfaces | 1.4.11 / 2.4.7 | 🟡 Major | Fixed: a 2px dark inner ring (12:1) under the amber outline |

### Operable
| # | Issue | WCAG | Severity | Status |
|---|-------|------|----------|--------|
| 3 | Pages scrolled sideways at 320 px: two-column grids had a 20–22rem minimum and the top bar did not wrap | 1.4.10 Reflow | 🟡 Major | Fixed: `minmax(min(Xrem, 100%), 1fr)` everywhere, the branch picker wraps to its own row |
| 4 | Each chart column was a tab stop (14 on the Today page) | 2.4.3 Focus order (usability) | 🟢 Minor | Fixed: one tab stop per chart, arrow keys and Home/End move between columns, the caption says so |
| 5 | Inline links in tables (invoice numbers) and checkboxes are under 44 px tall | 2.5.5 Target size (AAA) | 🟢 Minor | Accepted: inline text links are exempt; checkboxes sit inside a clickable label. All buttons and fields are at least 44 px (`min-height: 2.75rem`) |

### Understandable
No issues found. Every field has a visible label; errors name the field and say what to change (FieldError +
`aria-invalid` + `aria-describedby`); server errors appear as `role="alert"` text in the sheet.

### Robust
No issues found by axe. Tabs use `tablist`/`tab`/`aria-selected`; filter toggles use `aria-pressed`; the alert
bell has a hidden label and unread count; tank gauges and charts have text alternatives.

## Color contrast check
| Element | Foreground | Background | Ratio | Required | Pass |
|---------|-----------|------------|-------|----------|------|
| Body text | #23282c | #e7e9e4 | 12.2:1 | 4.5:1 | ✅ |
| Secondary text | #5b646a | #e7e9e4 | 4.9:1 | 4.5:1 | ✅ |
| Board labels | #d6e4e3 | #082a30 | 11.6:1 | 4.5:1 | ✅ |
| Amber readout | #f2a900 | #082a30 | 7.6:1 | 3:1 (large) | ✅ |
| Alarm figure on board | #ff8a80 | #082a30 | 6.7:1 | 3:1 (large) | ✅ |
| Navigation links | #d6e4e3 | #0e3b43 | 9.3:1 | 4.5:1 | ✅ |
| "Needs attention" chip | #7a5500 | #fbefcc | 5.9:1 | 4.5:1 | ✅ |
| "Urgent" chip | #b3261e | #f8dedb | 5.1:1 | 4.5:1 | ✅ |
| "Pass" chip | #23633e | #dcefe3 | 6.0:1 | 4.5:1 | ✅ |
| Field border | #7d847e | #ffffff | 3.8:1 | 3:1 | ✅ (was 1.6:1) |
| Focus ring inner | #23282c | #ffffff | 15:1 | 3:1 | ✅ (amber alone 2.0:1) |
| Chart columns | #0e3b43 | #ffffff | 12.2:1 | 3:1 | ✅ |

## Keyboard navigation
| Element | Tab order | Enter/Space | Escape | Arrow keys |
|---------|-----------|-------------|--------|------------|
| Skip link | First | Jumps to main | — | — |
| Side menu | Group by group, in reading order (right to left in Arabic) | Opens page | — | — |
| Top bar | Branch, alerts bell, language | Select / open / switch | — | Select changes branch |
| Side sheets | Trapped inside while open, focus returns to the opener | Submit | Closes | — |
| Tabs | One stop per tab button | Switch | — | — |
| Charts | One stop | — | — | Left/Right, Home/End move between columns; tooltip follows focus |

## Screen reader (from markup; confirm with VoiceOver/NVDA)
| Element | Announced as | Issue |
|---------|-------------|-------|
| Alerts bell | "Alerts, 6 unread" link | None |
| Tank gauge | "Tank is 8% full" image | None |
| Chart column | "09/12/2026: 740.92 SAR, 325 L" | None |
| Status chips | Text ("Urgent", "Pass") plus colour | None: never colour alone |

## Priority fixes
All major issues above are fixed (commit "Accessibility pass"). Remaining before launch: a real screen-reader pass in
Arabic and English on the sale, shift close and day close flows.
