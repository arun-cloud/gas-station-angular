import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { DailyFuel, DailyReport as DailyReportData, DailyRow } from '../../core/api/models';
import { FORMAT_PIPES, Formatter } from '../../core/format/format';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { ColumnChart, ColumnPoint } from '../../shared/ui/column-chart';
import { ToastService } from '../../shared/ui/toast';
import { InsightsApi } from './insights-api';
import { dailyTotals } from './report-math';

const FIRST_ROWS = 10;

/** Month at a glance: totals, sales chart and one line per day that opens to fuel, money and balances. */
@Component({
  selector: 'app-daily-report',
  imports: [TranslatePipe, ColumnChart, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './daily-report.html',
  styleUrls: ['./insights.scss', './daily-report.scss'],
})
export class DailyReport {
  readonly report = input.required<DailyReportData>();
  readonly today = input.required<string>();
  readonly currency = input.required<string>();
  readonly branch = input.required<{ id: string; code: string }>();

  private readonly api = inject(InsightsApi);
  private readonly toast = inject(ToastService);
  private readonly doc = inject(DOCUMENT);
  protected readonly making = signal(false);

  private readonly fmt = inject(Formatter);
  protected readonly i18n = inject(I18nService);

  /** Newest first; days before the first activity are left out. */
  protected readonly days = computed(() => {
    const all = this.report().days;
    const first = all.findIndex((d) => this.active(d));
    return first < 0 ? [] : all.slice(first).reverse();
  });
  protected readonly showAll = signal(false);
  protected readonly hiddenCount = computed(() => (this.showAll() ? 0 : Math.max(0, this.days().length - FIRST_ROWS)));
  protected readonly totals = computed(() => dailyTotals(this.report().days));
  /** Card part of the takings in percent, for the bar under the two figures. */
  protected readonly cardShare = computed(() => { const t = this.totals(); return t.sales > 0 ? Math.min(100, (t.card / t.sales) * 100) : null; });
  /** The latest day with sales starts open. */
  protected readonly openDay = linkedSignal<string | null>(() => this.days().find((d) => d.sales)?.day ?? null);

  protected readonly points = computed<ColumnPoint[]>(() =>
    this.report().days.map((d) => ({
      key: d.day, label: d.day.slice(8), value: d.sales,
      detail: this.i18n.t('reports.dayDetail', { day: this.fmt.date(d.day), total: this.fmt.money(d.sales), cur: this.currency(), litres: this.fmt.litres(d.litres, 0) }),
    })));
  protected readonly labelEvery = computed(() => Math.max(1, Math.ceil(this.points().length / 16)));

  /** Rows folded away on screen; print always shows every day. */
  protected older(index: number): boolean { return !this.showAll() && index >= FIRST_ROWS; }
  /** Money or fuel going out, without showing "-0". */
  protected minus(v: number): number { return v ? -v : 0; }
  protected toggle(d: DailyRow): void { this.openDay.update((o) => (o === d.day ? null : d.day)); }
  protected fuel(d: DailyRow, id: string): DailyFuel | undefined { return d.fuels.find((f) => f.fuelProductId === id); }
  protected hasAdjusted(d: DailyRow): boolean { return d.fuels.some((f) => f.adjusted !== 0); }
  protected belowZero(d: DailyRow): string {
    return this.report().fuels.filter((f) => { const x = this.fuel(d, f.id); return !!x && (x.opening < 0 || x.closing < 0); })
      .map((f) => this.i18n.localName(f)).join(this.i18n.lang() === 'ar' ? '، ' : ', ');
  }
  /** Downloads the day's performance summary, the same PDF the morning email carries. */
  protected openPdf(d: DailyRow): void {
    this.making.set(true);
    this.api.summaryPdf(this.branch().id, d.day, this.i18n.lang()).subscribe({
      next: (file) => {
        this.making.set(false);
        const url = URL.createObjectURL(file);
        const a = this.doc.createElement('a');
        a.href = url;
        a.download = `daily-summary-${this.branch().code}-${d.day}.pdf`;
        a.click();
        URL.revokeObjectURL(url);
      },
      error: () => { this.making.set(false); this.toast.show(this.i18n.t('reports.pdfFailed')); },
    });
  }
  private active(d: DailyRow): boolean {
    return !!(d.sales || d.expenses || d.supplierPayments || d.other || d.shiftOpen || d.fuels.some((f) => f.received || f.adjusted));
  }
}
