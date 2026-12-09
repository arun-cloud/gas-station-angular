# Accessibility audit: Forecourt, Oasis theme (whole app)
**Standard:** WCAG 2.1 AA | **Date:** 2026-12-10 | **Scope:** all 26 signed-in screens, the sale and shift detail pages,
sign-in and registration, in Arabic (RTL) and English, with demo data (3 tanks, 3 pumps, prices, an open shift,
10 sales, a tank dip). Re-run after the switch from the first theme to Oasis.

## Summary
**Issues found:** 6 | **Critical:** 0 | **Major:** 5 (fixed) | **Minor:** 1 (accepted, below)

One issue came from the new theme (finding 1). The other four major issues already existed and were not caught by
the first audit, which ran with less data in the tables.

Method: axe-core 4.10 (rules tagged wcag2a, wcag2aa, wcag21a, wcag21aa) on 80 views: 30 pages in each language plus
the add/edit sheet on the 10 pages that have one. Each page was also checked at 320 CSS px (400% zoom) for
sideways scrolling outside a table's own scroller. Contrast ratios were calculated from the design tokens. After the
fixes, every view passes axe with no violations and no page scrolls sideways at 320 px.

Not repeated: the keyboard walk-through. This change touched only styles, so tab order and keyboard handling are
unchanged from the first audit; the new focus ring was checked by contrast. Still not done: testing with a real
screen reader (VoiceOver, NVDA). Do that before launch.

## Findings

### Perceivable
| # | Issue | WCAG | Severity | Status |
|---|-------|------|----------|--------|
| 1 | "SAR" unit next to the takings figure on Sales and New sale was 4.05:1. It kept `opacity: 0.85` from the old dark board, which washed out the grey on white | 1.4.3 Contrast (minimum) | 🟡 Major | Fixed: opacity removed, now 5.6:1 |
| 6 | The amber warning dot is 2.0:1 against its pale yellow strip | 1.4.11 Non-text contrast | 🟢 Minor | Accepted: the dot is decoration; the strip's text ("1 unread alert", "Tank 3 low") carries the meaning |

### Operable
| # | Issue | WCAG | Severity | Status |
|---|-------|------|----------|--------|
| 2 | Shift page and shift detail scrolled sideways at 320 px (up to 676 px wide): the single-column grid used `1fr`, which cannot shrink below the meter table inside it | 1.4.10 Reflow | 🟡 Major | Fixed: `minmax(0, 1fr)`, so the table scrolls inside its own box |
| 3 | Settings pages (Fuels, Lists, and others) scrolled sideways at 320 px for the same reason, in the settings layout and the Lists grid | 1.4.10 Reflow | 🟡 Major | Fixed: `minmax(0, 1fr)` in both grids |
| 4 | Prices and Lists scrolled sideways: the visually hidden "Edit" column header is absolutely positioned and escaped the table's scroller | 1.4.10 Reflow | 🟡 Major | Fixed: `.table-wrap` is now `position: relative`, so hidden labels stay inside it |
| 5 | Payables in Arabic was 7 px too wide at 320 px: the three tabs did not wrap | 1.4.10 Reflow | 🟡 Major | Fixed: the tab group wraps and never exceeds the page width |

Carried over from the first audit and still in place: one tab stop per chart with arrow-key navigation; all buttons
and fields at least 44 px tall (inline table links and checkboxes inside clickable labels are the accepted exception).

### Understandable
No issues found. Every field has a visible label; errors name the field and say what to change (FieldError +
`aria-invalid` + `aria-describedby`); server errors appear as `role="alert"` text in the sheet.

### Robust
No issues found by axe. Tabs use `tablist`/`tab`/`aria-selected`; filter toggles use `aria-pressed`; the alert
bell has a hidden label and unread count; tank gauges and charts have text alternatives.

## Colour contrast (Oasis tokens)
| Element | Foreground | Background | Ratio | Required | Pass |
|---------|-----------|------------|-------|----------|------|
| Body text | #13201b | #f4f7f6 page / #ffffff card | 15.6 / 16.8:1 | 4.5:1 | ✅ |
| Secondary text | #5b6b65 | page / card / table header #f7faf9 | 5.2 / 5.6 / 5.4:1 | 4.5:1 | ✅ |
| Side menu link | #43524c | #ffffff | 8.2:1 | 4.5:1 | ✅ |
| Current menu item | #0a7558 | #e2f2eb | 4.9:1 | 4.5:1 | ✅ |
| Primary button text | #ffffff | #0a7558 | 5.7:1 | 4.5:1 | ✅ |
| Links and key figures | #0a7558 | #ffffff | 5.7:1 | 4.5:1 | ✅ |
| Warning chip | #8a5a00 | #fff3d6 | 5.4:1 | 4.5:1 | ✅ |
| Urgent chip | #b42318 | #fdecea | 5.7:1 | 4.5:1 | ✅ |
| Pass chip | #157347 | #e3f4ea | 5.1:1 | 4.5:1 | ✅ |
| Toast text | #ffffff | #13201b | 16.8:1 | 4.5:1 | ✅ |
| Field border | #7f8f88 | card / page | 3.4 / 3.1:1 | 3:1 | ✅ |
| Focus ring | #0a7558 | card / page | 5.7 / 5.3:1 | 3:1 | ✅ |
| Chart columns | #0a7558 | #ffffff | 5.7:1 | 3:1 | ✅ |
| Warning dot | #e5a00d | #fff3d6 | 2.0:1 | 3:1 | ⚠️ accepted (finding 6) |

## Keyboard navigation (unchanged by the theme)
| Element | Tab order | Enter/Space | Escape | Arrow keys |
|---------|-----------|-------------|--------|------------|
| Skip link | First (now a green button when focused) | Jumps to main | — | — |
| Side menu | Group by group, in reading order (right to left in Arabic) | Opens page | — | — |
| Top bar | Branch, alerts bell, language | Select / open / switch | — | Select changes branch |
| Side sheets | Trapped inside while open, focus returns to the opener | Submit | Closes | — |
| Tabs | One stop per tab button | Switch | — | — |
| Charts | One stop | — | — | Left/Right, Home/End move between columns; tooltip follows focus |

Focus indicator: 2px green outline with a 2px gap and a soft green halo, replacing the amber ring with a dark inner
ring.

## Screen reader (from markup, unchanged by the theme; examples from the first audit; confirm with VoiceOver/NVDA)
| Element | Announced as | Issue |
|---------|-------------|-------|
| Alerts bell | "Alerts, 6 unread" link | None |
| Tank gauge | "Tank is 8% full" image | None |
| Chart column | "09/12/2026: 740.92 SAR, 325 L" | None |
| Status chips | Text ("Urgent", "Pass") plus colour | None: never colour alone |

## Before launch
- Screen-reader pass in Arabic and English on the sale, shift close and day close flows.
- Re-run this audit after any further theme or layout change. The scripts used are not in the repo; the method is
  above (axe-core on every route in both languages, sheets opened, 320 px reflow check).
