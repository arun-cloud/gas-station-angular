import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { InvoiceStatus } from '../../core/api/models';
import { FORMAT_PIPES } from '../../core/format/format';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { BranchRequired } from '../../core/state/branch-required';
import { businessDayOf } from '../../core/state/business-day';
import { SessionStore } from '../../core/state/session-store';
import { loadable, loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { StateView } from '../../shared/ui/state-view';
import { SaleFilter, SalesApi } from './sales-api';

@Component({
  selector: 'app-sales-list',
  imports: [RouterLink, TranslatePipe, PageHeader, StateView, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './sales-list.html',
  styleUrl: './sales-list.scss',
})
export class SalesList {
  private readonly sales = inject(SalesApi);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);

  private readonly today = computed(() => {
    const s = this.session.settings();
    return s ? businessDayOf(new Date(), s.timeZone, s.businessDayCutoff) : new Date().toISOString().slice(0, 10);
  });

  protected readonly from = signal<string>('');
  protected readonly to = signal<string>('');
  protected readonly status = signal<InvoiceStatus | ''>('');
  protected readonly method = signal<string>('');
  protected readonly search = signal<string>('');
  protected readonly page = signal(1);

  /** Empty date fields mean "today's business day". */
  protected readonly range = computed(() => ({ from: this.from() || this.today(), to: this.to() || this.from() || this.today() }));

  private readonly filter = computed<SaleFilter | null>(() => {
    const branchId = this.session.branch()?.id;
    if (!branchId) return null;
    const r = this.range();
    return { branchId, from: r.from, to: r.to, status: this.status(), paymentMethod: this.method(), search: this.search().trim(), page: this.page() };
  });

  protected readonly list = loadableFor(this.filter, (f) => this.sales.list(f));
  protected readonly summary = loadableFor(
    () => { const f = this.filter(); return f ? { b: f.branchId, from: f.from, to: f.to } : null; },
    (k) => this.sales.summary(k.b, k.from, k.to),
  );
  protected readonly methods = loadable(() => this.sales.paymentMethods());
  protected readonly fuels = loadable(() => this.sales.fuels());

  /** API lists fuels by code; show the names staff know. */
  protected fuelNames(codes: string): string {
    const all = this.fuels.value() ?? [];
    return codes.split(', ').filter(Boolean).map((c) => {
      if (c === 'CARD') return this.i18n.t('shift.cardMachine');
      const f = all.find((x) => x.code === c);
      return f ? this.i18n.localName(f) : c;
    }).join(this.i18n.lang() === 'ar' ? '، ' : ', ');
  }
  protected readonly empty = computed(() => this.list.status() === 'ready' && !this.list.value()?.items.length);

  protected set<T>(target: { set(v: T): void }, value: T): void {
    target.set(value);
    this.page.set(1);
  }

  protected methodNames(codes: string): string {
    const all = this.methods.value() ?? [];
    return codes.split(', ').filter(Boolean).map((c) => {
      const m = all.find((x) => x.code === c);
      return m ? this.i18n.localName(m) : c;
    }).join(this.i18n.lang() === 'ar' ? '، ' : ', ');
  }
}
