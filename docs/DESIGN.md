# Design system: "Oasis"

The first theme ("Forecourt": petrol-blue rail, amber price-sign figures, flat grey) was replaced in December 2026
after the owner reviewed four complete alternatives side by side and picked this one. The goal is a calm, modern
look that stays readable for long shifts: light surfaces, one green accent, soft depth.

## Principles

- **One accent.** Green marks what you can act on or what is selected, and the key figure on each summary card.
  Everything else is neutral.
- **Cards for grouping, not decoration.** Panels, tables and summary boards are white cards with a soft shadow on a
  light grey-green page. Rows inside a card are ruled, not zebra-striped.
- **Amber means warning, and only that.** Alert strips, unread lamps, variance edges. It is never used for text on
  light backgrounds (use `--amber-ink`).
- **Status is text plus colour**, shown as rounded pills.

## Tokens

Token names are kept from the first theme so component styles did not need renaming. They live in
`web/src/styles.scss`; components use the custom properties only.

| Token | Hex | Use |
|-------|-----|-----|
| `--canopy` | `#0A7558` | Primary green: buttons, selected states, key figures, links, focus ring |
| `--canopy-strong` | `#075E47` | Hover on primary |
| `--canopy-soft` | `#E2F2EB` | Selected backgrounds (active nav item, highlighted row), focus halo |
| `--concrete` | `#F4F7F6` | Page background |
| `--surface-2` | `#F7FAF9` | Table header band, row hover, quiet button hover |
| `--lane` | `#FFFFFF` | Cards, tables, sheets, sidebar |
| `--kerb` | `#E1E8E5` | Borders and dividers |
| `--kerb-strong` | `#7F8F88` | Form field edges (3:1 on white and on the page) |
| `--asphalt` / `--asphalt-muted` | `#13201B` / `#5B6B65` | Body text / secondary text |
| `--amber` / `--amber-ink` | `#E5A00D` / `#8A5A00` | Warning fills and edges / warning text |
| `--go` / `--halt` / `--info` | `#157347` / `#B42318` / `#175CD3` | Status, each with a matching `-soft` background |
| `--shadow-card` | two soft layers | Cards, tables, summary boards |

Type:
- **Readex Pro** for all text and figures (bundled through `@fontsource/readex-pro`, weights 400–700). One family
  covers Arabic and Latin with matching weight and rhythm.
- Figures (class `.num`) use the same family with tabular numerals so columns line up.
- Scale: ratio 1.25 from 15px (`--step--1` to `--step-4`).

Shape: 10px radius on controls, 14px on cards, pill-shaped status badges.

## Layout

```
┌──────────────────────────────────────┬──────────┐
│ language · alerts   (top bar, white) │ [MAIN]   │
├──────────────────────────────────────┤ Branch   │
│ [action]                  Page title │ ──────── │
│                             subtitle │ ▌Today ▐ │  ← active item: green text on soft green
│ ┌── summary card ─────────────────┐  │ Shift    │
│ │ 0.00 (large green figure) │ … │ │  │ Sales    │
│ └─────────────────────────────────┘  │ …        │
│ ┌──────────── table card ─────────┐  │ user     │
│ └─────────────────────────────────┘  │          │
└──────────────────────────────────────┴──────────┘
                     (Arabic, right-to-left)
```

- The white sidebar sits on the start side, so it is on the right in Arabic. All spacing uses logical properties
  (`margin-inline-start`, `inset-inline-*`), so RTL needs no separate stylesheet.
- The branch code sits in a green tile at the top of the sidebar, beside the branch name.
- Summary boards (Today, Shift, Sales, Prices, Cash, Close day, Purchasing, Insights, New sale) are white cards with
  the main figure in large green numerals and the rest in body text.
- Forms open in a side sheet (native `<dialog>`) so the list stays in view. Focus trapping and Escape come from the
  browser.
- Below 52rem the sidebar becomes a slide-in drawer.

- Close shift draws each opening reading as the counter wheels on the pump (part litres on soft green), so staff can
  compare it with the pump digit by digit. A heavier rule separates one pump from the next.
- The daily report shows card and cash as one bar, because together they make up the takings.
- Section names in the sidebar are in sentence case like all other text.

## Accessibility

- Text colours meet 4.5:1 on their backgrounds; field edges and the focus ring meet 3:1.
- Focus ring: 2px green outline with a soft green halo. Skip link to main content.
- Status always has text plus colour.
- Controls are 44px tall; small buttons are 36px, used only inside dense tables.
- Motion: colour transitions, the sheet slide and the loading blink; all stop under `prefers-reduced-motion`.
- axe-core (WCAG 2.1 AA) passes on every screen in both languages with this theme; details in `ACCESSIBILITY.md`.

## Copy

Sentence case, plain verbs, actions keep their name through the flow ("Approve" → "Account approved").
Errors say what happened and what to do. The Arabic strings are written for Saudi users, not machine-translated
word for word; have a native speaker review before go-live.
