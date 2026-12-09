import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { niceTicks } from '../../features/insights/report-math';
import { TranslatePipe } from '../../core/i18n/i18n.service';

export interface ColumnPoint {
  key: string;
  /** Short axis label, e.g. the day of month. */
  label: string;
  value: number;
  /** Text for the tooltip and screen readers, e.g. "Mon 08/12: 12,400.00 SAR, 5,210 L". */
  detail: string;
}

/**
 * One-series column chart drawn with plain elements: columns no wider than 24px with rounded tops,
 * hairline gridlines at round values, a tooltip on hover and keyboard focus, and the highlighted
 * column (usually today) in amber. Time runs left to right in both languages, like the digits.
 */
@Component({
  selector: 'app-column-chart',
  imports: [TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <figure class="chart" dir="ltr">
      <figcaption class="visually-hidden">{{ caption() }}. {{ 'chart.keys' | t }}</figcaption>
      <div class="plot" [style.--cols]="points().length">
        <div class="grid" aria-hidden="true">
          @for (t of ticks(); track t) {
            <div class="tick" [style.inset-block-end.%]="(t / top()) * 100"><span>{{ tickLabel(t) }}</span></div>
          }
        </div>
        <ul class="cols" [attr.aria-label]="caption()" (keydown)="onKey($event)">
          @for (p of points(); track p.key; let i = $index) {
            <li [attr.tabindex]="i === focusIndex() ? 0 : -1" [class.hi]="p.key === highlight()" [class.on]="active() === p.key" [attr.aria-label]="p.detail"
                (mouseenter)="active.set(p.key)" (mouseleave)="active.set(null)" (focus)="onFocus(i, p.key)" (blur)="active.set(null)">
              <span class="bar" [style.block-size.%]="top() ? (p.value / top()) * 100 : 0"></span>
              @if (active() === p.key) { <span class="tip" role="tooltip">{{ p.detail }}</span> }
            </li>
          }
        </ul>
      </div>
      <div class="axis" aria-hidden="true">
        @for (p of points(); track p.key; let i = $index) {
          <span [class.hi]="p.key === highlight()">{{ i % labelEvery() === 0 || p.key === highlight() ? p.label : '' }}</span>
        }
      </div>
    </figure>
  `,
  styles: `
    :host { display: block; }
    .chart { margin: 0; padding-inline-start: 3.25rem; }
    .plot { position: relative; block-size: var(--chart-h, 11rem); }
    .grid { position: absolute; inset: 0; }
    .tick { position: absolute; inset-inline: 0; border-block-start: 1px solid var(--chart-grid, var(--concrete));
      span { position: absolute; inset-inline-end: calc(100% + 0.5rem); translate: 0 -50%; font-size: 0.72rem; color: var(--chart-ink, var(--asphalt-muted)); white-space: nowrap; font-variant-numeric: tabular-nums; } }
    .cols { position: absolute; inset: 0; list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(var(--cols), 1fr); align-items: end; }
    li { position: relative; block-size: 100%; display: flex; align-items: flex-end; justify-content: center; outline: none; cursor: default; }
    li:focus-visible { outline: 2px solid var(--amber); outline-offset: -2px; border-radius: 2px; }
    .bar { display: block; inline-size: min(24px, 62%); min-block-size: 1px; background: var(--chart-bar, var(--canopy)); border-radius: 4px 4px 0 0; }
    li.hi .bar { background: var(--amber); }
    li.on .bar { filter: brightness(1.25); }
    .tip { position: absolute; inset-block-end: calc(100% + 0.25rem); inset-inline-start: 50%; translate: -50% 0; z-index: 5; inline-size: max-content; max-inline-size: 16rem;
      padding: 0.35rem 0.6rem; border-radius: 3px; background: var(--asphalt); color: #fff; font-size: 0.78rem; line-height: 1.35; pointer-events: none; }
    li:first-child .tip { translate: -20% 0; } li:last-child .tip { translate: -80% 0; }
    .axis { display: grid; grid-template-columns: repeat(var(--cols-n), 1fr); margin-block-start: 0.35rem; font-size: 0.72rem; color: var(--chart-ink, var(--asphalt-muted)); text-align: center; font-variant-numeric: tabular-nums;
      .hi { color: var(--chart-ink-strong, var(--asphalt)); font-weight: 600; } }
  `,
  host: { '[style.--cols-n]': 'points().length' },
})
export class ColumnChart {
  readonly points = input.required<ColumnPoint[]>();
  readonly highlight = input<string | null>(null);
  readonly caption = input.required<string>();
  /** Formats an axis value; defaults to compact thousands. */
  readonly tickFormat = input<(v: number) => string>((v) => (v >= 10_000 ? `${Math.round(v / 1000)}K` : v.toLocaleString('en-US')));
  /** Show every nth axis label so they never collide. */
  readonly labelEvery = input(1);

  protected readonly active = signal<string | null>(null);
  protected readonly ticks = computed(() => niceTicks(Math.max(0, ...this.points().map((p) => p.value))));
  protected readonly top = computed(() => this.ticks()[this.ticks().length - 1] || 1);
  protected tickLabel(v: number): string { return this.tickFormat()(v); }

  /** One tab stop for the whole chart (the highlighted column, else the last); arrow keys move between columns. */
  private readonly focused = signal<number | null>(null);
  protected readonly focusIndex = computed(() => {
    const f = this.focused();
    if (f !== null && f < this.points().length) return f;
    const hi = this.points().findIndex((p) => p.key === this.highlight());
    return hi >= 0 ? hi : this.points().length - 1;
  });
  protected onFocus(i: number, key: string): void {
    this.focused.set(i);
    this.active.set(key);
  }
  protected onKey(e: KeyboardEvent): void {
    const n = this.points().length;
    const cur = this.focusIndex();
    // The plot is always left to right, so the arrows are too, in both languages.
    const next = e.key === 'ArrowRight' ? cur + 1 : e.key === 'ArrowLeft' ? cur - 1 : e.key === 'Home' ? 0 : e.key === 'End' ? n - 1 : null;
    if (next === null || next < 0 || next >= n) return;
    e.preventDefault();
    const items = (e.currentTarget as HTMLElement).querySelectorAll<HTMLElement>('li');
    this.focused.set(next);
    items[next]?.focus();
  }
}
