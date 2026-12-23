import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { DailyReport as DailyReportData, MarginReport, SalesReport, VatReport } from '../../core/api/models';
import { FORMAT_PIPES, Formatter } from '../../core/format/format';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { TranslationKey } from '../../core/i18n/en';
import { BranchRequired } from '../../core/state/branch-required';
import { businessDayOf } from '../../core/state/business-day';
import { SessionStore } from '../../core/state/session-store';
import { ColumnChart, ColumnPoint } from '../../shared/ui/column-chart';
import { loadable, loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { StateView } from '../../shared/ui/state-view';
import { PurchasingApi } from '../purchasing/purchasing-api';
import { DailyReport } from './daily-report';
import { InsightsApi } from './insights-api';
import { CsvCell, RangePreset, dailyCsv, presetRange, rangeDays, toCsv } from './report-math';

type Tab = 'daily' | 'sales' | 'margin' | 'vat';
const MAX_DAYS = 366;

/** Day by day, sales, fuel margin and VAT for a date range, with CSV export. */
@Component({
  selector: 'app-reports',
  imports: [TranslatePipe, PageHeader, StateView, BranchRequired, ColumnChart, DailyReport, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './reports.html',
  styleUrl: './insights.scss',
})
export class ReportsPage {
  private readonly api = inject(InsightsApi);
  private readonly purchasing = inject(PurchasingApi);
  private readonly fmt = inject(Formatter);
  private readonly doc = inject(DOCUMENT);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);

  protected readonly tabs: readonly Tab[] = ['daily', 'sales', 'margin', 'vat'];
  protected readonly presets: readonly RangePreset[] = ['thisMonth', 'lastMonth', 'last30', 'thisYear'];
  protected readonly tab = signal<Tab>('daily');

  protected readonly today = computed(() => {
    const s = this.session.settings();
    return s ? businessDayOf(new Date(), s.timeZone, s.businessDayCutoff) : new Date().toISOString().slice(0, 10);
  });
  protected readonly from = signal(presetRange('thisMonth', this.today()).from);
  protected readonly to = signal(this.today());

  protected readonly rangeError = computed<TranslationKey | null>(() => {
    if (!this.from() || !this.to()) return 'reports.rangeMissing';
    if (this.to() < this.from()) return 'reports.rangeBackwards';
    if (rangeDays(this.from(), this.to()) > MAX_DAYS) return 'reports.rangeTooLong';
    return null;
  });

  private key(t: Tab) {
    return () => {
      const b = this.session.branch();
      return b && this.tab() === t && !this.rangeError() ? { branchId: b.id, from: this.from(), to: this.to() } : null;
    };
  }
  protected readonly daily = loadableFor(this.key('daily'), (q) => this.api.dailyReport(q));
  protected readonly sales = loadableFor(this.key('sales'), (q) => this.api.salesReport(q));
  protected readonly margin = loadableFor(this.key('margin'), (q) => this.api.marginReport(q));
  protected readonly vat = loadableFor(this.key('vat'), (q) => this.api.vatReport(q));
  protected readonly methods = loadable(() => this.purchasing.paymentMethods());

  protected readonly salesEmpty = computed(() => this.sales.status() === 'ready' && !this.sales.value()?.totals.litres);
  protected readonly marginEmpty = computed(() => this.margin.status() === 'ready' && !this.margin.value()?.revenue && !this.margin.value()?.expenses);

  protected readonly dayPoints = computed<ColumnPoint[]>(() =>
    (this.sales.value()?.days ?? []).map((d) => ({
      key: d.day,
      label: d.day.slice(8),
      value: d.total,
      detail: this.i18n.t('reports.dayDetail', { day: this.fmt.date(d.day), total: this.fmt.money(d.total), cur: this.currency(), litres: this.fmt.litres(d.litres, 0) }),
    })));
  protected readonly labelEvery = computed(() => Math.max(1, Math.ceil(this.dayPoints().length / 16)));
  protected readonly fuelMax = computed(() => Math.max(1, ...(this.sales.value()?.byFuel ?? []).map((f) => f.total)));
  protected readonly payMax = computed(() => Math.max(1, ...(this.sales.value()?.byPayment ?? []).map((p) => p.amount)));
  protected readonly moneyTick = (v: number) => (v >= 10_000 ? `${Math.round(v / 1000)}K` : this.fmt.number(v, 0));

  protected currency(): string { return this.session.settings()?.currency ?? ''; }
  protected tabKey(t: Tab): TranslationKey {
    const keys: Record<Tab, TranslationKey> = { daily: 'reports.daily', sales: 'reports.sales', margin: 'reports.margin', vat: 'reports.vat' };
    return keys[t];
  }
  protected presetKey(p: RangePreset): TranslationKey {
    const keys: Record<RangePreset, TranslationKey> = {
      thisMonth: 'reports.thisMonth', lastMonth: 'reports.lastMonth', last30: 'reports.last30', thisYear: 'reports.thisYear',
    };
    return keys[p];
  }
  protected isPreset(p: RangePreset): boolean {
    const r = presetRange(p, this.today());
    return r.from === this.from() && r.to === this.to();
  }
  protected applyPreset(p: RangePreset): void {
    const r = presetRange(p, this.today());
    this.from.set(r.from);
    this.to.set(r.to);
  }
  protected setFrom(v: string): void { this.from.set(v); }
  protected setTo(v: string): void { this.to.set(v); }

  protected fuelName(f: { fuelName: string; fuelNameAr: string | null }): string {
    return this.i18n.localName({ name: f.fuelName, nameAr: f.fuelNameAr });
  }
  protected methodName(code: string): string {
    if (code === 'CARD') return this.i18n.t('shift.cardMachine');
    const m = this.methods.value()?.find((x) => x.code === code);
    return m ? this.i18n.localName(m) : code;
  }
  protected pct(part: number, whole: number): number { return whole ? (part / whole) * 100 : 0; }

  /** Download what the current tab shows as CSV. */
  protected exportCsv(): void {
    const t = this.tab();
    const csv = t === 'daily' ? this.dailyCsv(this.daily.value()) : t === 'sales' ? this.salesCsv(this.sales.value()) : t === 'margin' ? this.marginCsv(this.margin.value()) : this.vatCsv(this.vat.value());
    if (!csv) return;
    const url = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8' }));
    const a = this.doc.createElement('a');
    a.href = url;
    a.download = `${t}-${this.session.branch()?.code ?? ''}-${this.from()}-${this.to()}.csv`;
    a.click();
    URL.revokeObjectURL(url);
  }

  protected print(): void { this.doc.defaultView?.print(); }

  private dailyCsv(r: DailyReportData | null): string | null { return r ? dailyCsv(r) : null; }
  private salesCsv(r: SalesReport | null): string | null {
    if (!r) return null;
    const rows: CsvCell[][] = r.days.map((d) => [d.day, d.invoices, d.litres, d.net, d.vat, d.total]);
    rows.push(['TOTAL', r.totals.invoices, r.totals.litres, r.totals.net, r.totals.vat, r.totals.total]);
    return toCsv(['day', 'invoices', 'litres', 'net', 'vat', 'total'], rows);
  }
  private marginCsv(r: MarginReport | null): string | null {
    if (!r) return null;
    const rows: CsvCell[][] = r.fuels.map((f) => [f.fuelCode, f.fuelName, f.litres, f.revenue, f.unitCost, f.cost, f.margin, f.marginPerLitre]);
    rows.push(['TOTAL', '', '', r.revenue, '', r.fuelCost, r.grossMargin, '']);
    rows.push(['EXPENSES', '', '', '', '', '', -r.expenses, '']);
    rows.push(['OPERATING_RESULT', '', '', '', '', '', r.operatingResult, '']);
    return toCsv(['fuel_code', 'fuel', 'litres', 'revenue_net', 'unit_cost', 'cost', 'margin', 'margin_per_litre'], rows);
  }
  private vatCsv(r: VatReport | null): string | null {
    if (!r) return null;
    return toCsv(['line', 'net', 'vat'], [
      ['sales', r.salesNet, r.outputVat],
      ['supplier_bills', r.purchasesNet, r.purchasesVat],
      ['expenses', r.expensesNet, r.expensesVat],
      ['input_vat_total', '', r.inputVat],
      ['net_vat_due', '', r.netVatDue],
    ]);
  }
}
