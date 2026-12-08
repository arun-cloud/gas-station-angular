# Design system: "Forecourt"

The brief asked for a look that does not read as a generic AI-made dashboard. The direction comes from the place the
product is used: the fuel station forecourt.

## Source material

- **The canopy**: the deep petrol-blue band over the pumps. It becomes the navigation rail and the primary colour.
- **The price totem**: tall condensed amber figures on a dark sign. It becomes the one loud element, used only for
  figures people read at a glance (the branch code in the rail, the day board on the Today screen, later meter totals).
- **Concrete, kerb and lane paint**: cool grey ground, light grey kerbs as borders, white lanes as surfaces.

## Tokens

| Token | Hex | Use |
|-------|-----|-----|
| `--canopy` | `#0E3B43` | Rail, primary buttons, selected states |
| `--canopy-strong` | `#082A30` | Totem and day board backgrounds, button hover |
| `--amber` | `#F2A900` | Readout figures on dark, focus ring. Never text on light backgrounds |
| `--amber-ink` | `#7A5500` | Amber-family text on light (warnings) |
| `--concrete` | `#E7E9E4` | Page background |
| `--lane` | `#FFFFFF` | Panels, tables, sheets |
| `--kerb` | `#C9CEC8` | Borders |
| `--asphalt` | `#23282C` | Body text |
| `--go` / `--halt` | `#23633E` / `#B3261E` | Status with matching soft backgrounds; always paired with a text label |

Type:
- **IBM Plex Sans Arabic** for all text. One family covers Arabic and Latin with matching weight and rhythm.
- **Barlow Condensed** for figures only (class `.num`): codes, litres, money, times. Tabular numerals, sign-like.
- Scale: ratio 1.25 from 15px (`--step--1` to `--step-4`).

Shape: 3px radius on controls, 6px on panels, no drop shadows. Tables are ruled, not zebra-striped.

## Layout

```
┌──────────┬──────────────────────────────────────┐
│ TOTEM    │ top bar: branch switcher · language  │
│ RUH-01   ├──────────────────────────────────────┤
│──amber───│ Page title                [action]   │
│ Today    │ subtitle                             │
│ Branches │ filters ............ search          │
│ Users    │ ┌──────────── table ───────────────┐ │
│ Settings │ └──────────────────────────────────┘ │
│ user     │                                      │
└──────────┴──────────────────────────────────────┘
```

- The rail sits on the start side, so it moves to the right in Arabic. All spacing uses logical properties
  (`margin-inline-start`, `inset-inline-*`), so RTL needs no separate stylesheet.
- Forms open in a side sheet (native `<dialog>`) so the list stays in view. Focus trapping and Escape come from the
  browser.
- Below 52rem the rail becomes a slide-in drawer.

## UI UX Pro Max cross-check

Arun asked to run the UI UX Pro Max skill (nextlevelbuilder/ui-ux-pro-max-skill). Its design-system generator, for
"fuel station operations dashboard", recommended:

- Pattern: App shell with sidebar, filter bar, status strip, data table, detail panel. **Adopted.**
- Density 8/10, keyboard-first, semantic status badges, 1px borders. **Adopted.**
- Checklist items: SVG icons not emoji, 44px touch targets, visible focus, reduced motion, 4.5:1 contrast. **Adopted**
  (controls are 44px tall; small buttons 36px only inside dense tables).
- Palette slate `#334155` + green `#059669` and Fira Sans/Fira Code. **Not adopted.** That combination is the generic
  admin look the brief rejects, and Fira has no Arabic glyphs.

## Accessibility

- axe-core (WCAG 2.1 AA) runs clean on every Phase 1 screen in both languages.
- Status always has text plus colour. Focus ring is a 3px amber outline. Skip link to main content.
- Motion: only the sheet slide and the loading blink; both stop under `prefers-reduced-motion`.

## Copy

Sentence case, plain verbs, actions keep their name through the flow ("Approve" → "Account approved").
Errors say what happened and what to do. The Arabic strings are written for Saudi users, not machine-translated
word for word; have a native speaker review before go-live.
