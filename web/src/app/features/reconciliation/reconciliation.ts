import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiService, toProblem } from '../../core/api/api.service';
import { DayCloseListItem, DayReconciliation, PagedResult, StockFlag } from '../../core/api/models';
import { FORMAT_PIPES } from '../../core/format/format';
import { EnumLabelPipe, I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { BranchRequired } from '../../core/state/branch-required';
import { businessDayOf } from '../../core/state/business-day';
import { SessionStore } from '../../core/state/session-store';
import { nullIfEmpty } from '../../shared/ui/form-utils';
import { loadable, loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { SalesApi } from '../sales/sales-api';
import { CheckState, CloseOutCheck, closeOutChecks } from './close-out';
import { TranslationKey } from '../../core/i18n/en';

/** Day close: one business day's sales, meters, cash and wet stock side by side, then lock it. */
@Component({
  selector: 'app-reconciliation',
  imports: [ReactiveFormsModule, RouterLink, TranslatePipe, EnumLabelPipe, PageHeader, StateView, Sheet, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './reconciliation.html',
  styleUrl: './reconciliation.scss',
})
export class ReconciliationPage {
  private readonly api = inject(ApiService);
  private readonly sales = inject(SalesApi);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);

  protected readonly tab = signal<'day' | 'closed'>('day');
  /** The requested day; null asks the server for the current business day. */
  protected readonly day = signal<string | null>(null);
  protected readonly page = signal(1);

  protected readonly rec = loadableFor(
    () => (this.session.branch() ? { b: this.session.branch()!.id, d: this.day() } : null),
    (q) => this.api.get<DayReconciliation>('/api/reconciliation/day', q.d ? { branchId: q.b, day: q.d } : { branchId: q.b }),
  );
  protected readonly closed = loadableFor(
    () => (this.session.branch() && this.tab() === 'closed' ? { b: this.session.branch()!.id, p: this.page() } : null),
    (q) => this.api.get<PagedResult<DayCloseListItem>>('/api/reconciliation/closed-days', { branchId: q.b, page: q.p, pageSize: 20 }),
  );
  protected readonly closedEmpty = computed(() => this.closed.status() === 'ready' && !this.closed.value()?.items.length);
  protected readonly methods = loadable(() => this.sales.paymentMethods());

  protected readonly today = computed(() => {
    const s = this.session.settings();
    return s ? businessDayOf(new Date(), s.timeZone, s.businessDayCutoff) : new Date().toISOString().slice(0, 10);
  });
  protected readonly shown = computed(() => this.rec.value()?.businessDay ?? this.day() ?? this.today());
  protected readonly checks = computed(() => {
    const r = this.rec.value();
    return r ? closeOutChecks(r, this.session.settings()?.cashVarianceTolerance ?? 0) : [];
  });
  protected readonly flagged = computed(() => this.rec.value()?.wetStock.filter((w) => w.flag !== 'Ok').length ?? 0);

  protected readonly sheetOpen = signal(false);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly closeForm = inject(FormBuilder).nonNullable.group({ notes: ['', Validators.maxLength(500)] });

  protected step(days: number): void {
    const d = new Date(this.shown() + 'T00:00:00Z');
    d.setUTCDate(d.getUTCDate() + days);
    this.pick(d.toISOString().slice(0, 10));
  }

  protected pick(value: string): void {
    if (!value) return;
    this.day.set(value > this.today() ? this.today() : value);
  }

  protected openDay(day: string): void {
    this.tab.set('day');
    this.day.set(day);
  }

  protected methodName(code: string): string {
    if (code === 'CARD') return this.i18n.t('shift.cardMachine');
    const m = (this.methods.value() ?? []).find((x) => x.code === code);
    return m ? this.i18n.localName(m) : code;
  }

  protected checkMark(state: CheckState): string {
    return state === 'ok' ? 'M5 12l5 5 9-10' : state === 'warn' ? 'M12 6v8M12 18v.5' : 'M6 12h12';
  }

  protected blockerKey(b: string): TranslationKey {
    return b === 'FutureDay' ? 'recon.blockerFutureDay' : 'recon.blockerOpenShift';
  }
  protected checkKey(k: CloseOutCheck['key']): TranslationKey {
    return `recon.check.${k}`;
  }
  protected stateKey(s: CheckState): TranslationKey {
    return `recon.state.${s}`;
  }
  protected flagKey(f: StockFlag): TranslationKey {
    return `recon.flag${f}`;
  }

  protected openClose(): void {
    this.formError.set(null);
    this.closeForm.reset();
    this.sheetOpen.set(true);
  }

  protected closeDay(): void {
    const r = this.rec.value();
    if (!r || this.closeForm.invalid) return;
    this.busy.set(true);
    this.formError.set(null);
    this.api.post<DayReconciliation>('/api/reconciliation/day/close', {
      branchId: r.branchId, businessDay: r.businessDay, notes: nullIfEmpty(this.closeForm.controls.notes.value),
    }).subscribe({
      next: () => {
        this.busy.set(false);
        this.sheetOpen.set(false);
        this.toast.show(this.i18n.t('recon.closedToast'));
        this.rec.reload();
      },
      error: (e: unknown) => {
        this.busy.set(false);
        this.formError.set(toProblem(e).title);
      },
    });
  }
}
