import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { toProblem } from '../../core/api/api.service';
import { ClosingReading, Shift, ShiftReading } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { FORMAT_PIPES } from '../../core/format/format';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { BranchRequired } from '../../core/state/branch-required';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { ServerErrors, nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { previewSale } from '../sales/sale-math';
import { ShiftApi } from './shift-api';
import { cashVariance, meterDigits, meterLitres, meterTotals, unbilledLitres } from './shift-math';
import { ShiftReport } from './shift-report';

interface Draft {
  closing: string;
  test: string;
}

/** The current shift: open it, keep meter readings and cash drops during it, and close it with a cash count. */
@Component({
  selector: 'app-shift',
  imports: [ReactiveFormsModule, RouterLink, TranslatePipe, PageHeader, StateView, Sheet, FieldError, BranchRequired, ShiftReport, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './shift.html',
  styleUrl: './shift.scss',
})
export class ShiftPage {
  private readonly shifts = inject(ShiftApi);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly auth = inject(AuthService);

  private readonly branchId = computed(() => this.session.branch()?.id ?? null);
  protected readonly current = loadableFor(this.branchId, (id) => this.shifts.current(id));
  /** The shift just closed on this screen, shown as its report until the next one opens. */
  protected readonly justClosed = signal<Shift | null>(null);

  protected readonly drafts = signal<Record<string, Draft>>({});
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});
  protected readonly sheet = signal<'drop' | 'close' | null>(null);

  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly openForm = this.fb.group({
    openingFloat: [0, [Validators.required, Validators.min(0), Validators.max(1_000_000)]],
    notes: ['', Validators.maxLength(500)],
  });
  protected readonly dropForm = this.fb.group({
    amount: [0, [Validators.required, Validators.min(0.01)]],
    reference: ['', Validators.maxLength(50)],
    note: ['', Validators.maxLength(300)],
  });
  protected readonly closeForm = this.fb.group({
    countedCash: [0, [Validators.required, Validators.min(0)]],
    notes: ['', Validators.maxLength(500)],
  });
  private readonly counted = signal(0);
  protected readonly totalsForm = this.fb.group({
    cardTotal: this.fb.control<number | null>(null, [Validators.required, Validators.min(0)]),
    countedCash: this.fb.control<number | null>(null, [Validators.required, Validators.min(0)]),
    notes: ['', Validators.maxLength(500)],
  });
  private readonly totalsValue = toSignal(this.totalsForm.valueChanges, { initialValue: this.totalsForm.value });

  /** Sales, litres and expected cash as the meters and the card total are typed (shift-totals branches). */
  protected readonly live = computed(() => {
    const s = this.current.value();
    const set = this.session.settings();
    this.drafts();
    if (!s || !set || s.salesEntry !== 'ShiftTotals') return null;
    const meters = new Map(s.readings.map((r) => [r.nozzleId, this.meter(r)]));
    const v = this.totalsValue();
    const t = meterTotals(s, meters, Number(v.cardTotal) || 0, set.vatRate, set.pricesIncludeVat);
    const hasCash = v.countedCash !== null && v.countedCash !== undefined;
    const variance = hasCash ? cashVariance(Number(v.countedCash), t.expected) : null;
    return { ...t, variance, needsNote: variance !== null && Math.abs(variance) > s.varianceTolerance };
  });
  /** Meter litres and amounts per fuel, for the top board. */
  protected readonly liveFuels = computed(() => {
    const s = this.current.value();
    this.drafts();
    const byFuel = new Map<string, { name: string; litres: number }>();
    for (const r of s?.readings ?? []) {
      const f = byFuel.get(r.fuelProduct.id) ?? { name: this.i18n.localName(r.fuelProduct), litres: 0 };
      f.litres += Math.max(0, this.meter(r) ?? 0);
      byFuel.set(r.fuelProduct.id, f);
    }
    return [...byFuel.values()];
  });

  constructor() {
    // Start the reading drafts from what the server holds whenever a shift loads.
    effect(() => {
      const s = this.current.value();
      if (!s) return;
      const next: Record<string, Draft> = {};
      for (const r of s.readings) next[r.nozzleId] = { closing: r.closingReading?.toString() ?? '', test: r.testLitres ? String(r.testLitres) : '' };
      this.drafts.set(next);
    });
    this.closeForm.controls.countedCash.valueChanges.subscribe((v) => this.counted.set(Number(v) || 0));
  }

  protected draft(r: ShiftReading): Draft {
    return this.drafts()[r.nozzleId] ?? { closing: '', test: '' };
  }

  protected setDraft(r: ShiftReading, field: keyof Draft, value: string): void {
    this.drafts.update((d) => ({ ...d, [r.nozzleId]: { ...this.draft(r), [field]: value } }));
  }

  protected meter(r: ShiftReading): number | null {
    const d = this.draft(r);
    return d.closing === '' ? null : meterLitres(r.openingReading, Number(d.closing), Number(d.test) || 0);
  }

  protected unbilled(r: ShiftReading): number | null {
    return unbilledLitres(r, this.meter(r));
  }

  protected amount(r: ShiftReading): number | null {
    const m = this.meter(r);
    const set = this.session.settings();
    if (m === null || m < 0 || !set || !r.unitPrice) return null;
    return previewSale('litres', m, r.unitPrice, set.vatRate, set.pricesIncludeVat)?.total ?? 0;
  }

  protected readonly drums = meterDigits;

  protected readonly missing = computed(() => {
    const s = this.current.value();
    return s ? s.readings.filter((r) => (this.drafts()[r.nozzleId]?.closing ?? '') === '').length : 0;
  });

  protected readonly variance = computed(() => {
    const s = this.current.value();
    return s ? cashVariance(this.counted(), s.cash.expected) : 0;
  });
  protected readonly needsNote = computed(() => {
    const s = this.current.value();
    return !!s && Math.abs(this.variance()) > s.varianceTolerance;
  });

  private payload(): ClosingReading[] {
    const s = this.current.value();
    return (s?.readings ?? []).map((r) => {
      const d = this.draft(r);
      return { nozzleId: r.nozzleId, closingReading: d.closing === '' ? null : Number(d.closing), testLitres: Number(d.test) || 0 };
    });
  }

  protected open(): void {
    const branchId = this.branchId();
    if (!branchId || !readyToSubmit(this.openForm)) return;
    const v = this.openForm.getRawValue();
    this.run(this.shifts.open(branchId, v.openingFloat, nullIfEmpty(v.notes)), (s) => {
      this.justClosed.set(null);
      this.current.set(s);
      this.toast.show(this.i18n.t('shift.opened'));
    });
  }

  protected saveReadings(s: Shift): void {
    this.run(this.shifts.saveReadings(s.id, this.payload()), (updated) => {
      this.current.set(updated);
      this.toast.show(this.i18n.t('shift.readingsSaved'));
    });
  }

  protected openSheet(kind: 'drop' | 'close'): void {
    this.formError.set(null);
    this.serverErrors.set({});
    if (kind === 'drop') this.dropForm.reset({ amount: 0, reference: '', note: '' });
    if (kind === 'close') {
      this.closeForm.reset({ countedCash: 0, notes: '' });
      this.counted.set(0);
    }
    this.sheet.set(kind);
  }

  protected drop(s: Shift): void {
    if (!readyToSubmit(this.dropForm)) return;
    const v = this.dropForm.getRawValue();
    this.run(this.shifts.drop(s.id, v.amount, nullIfEmpty(v.reference), nullIfEmpty(v.note)), (updated) => {
      this.current.set(updated);
      this.sheet.set(null);
      this.toast.show(this.i18n.t('shift.dropRecorded'));
    });
  }

  protected close(s: Shift): void {
    if (!readyToSubmit(this.closeForm)) return;
    const v = this.closeForm.getRawValue();
    if (this.needsNote() && !v.notes.trim()) {
      this.closeForm.controls.notes.setErrors({ required: true });
      this.closeForm.controls.notes.markAsTouched();
      return;
    }
    this.run(this.shifts.close(s.id, v.countedCash, nullIfEmpty(v.notes), this.payload()), (closed) => {
      this.sheet.set(null);
      this.justClosed.set(closed);
      this.current.set(null);
      this.toast.show(this.i18n.t('shift.closed'));
    });
  }

  /** Close a shift-totals shift: meters, card machine total and counted cash in one step. */
  protected closeTotals(s: Shift): void {
    const notes = this.totalsForm.controls.notes;
    if (this.live()?.needsNote && !notes.value.trim()) {
      notes.setErrors({ required: true });
      notes.markAsTouched();
      return;
    }
    if (!readyToSubmit(this.totalsForm)) return;
    const v = this.totalsForm.getRawValue();
    this.run(this.shifts.close(s.id, Number(v.countedCash), nullIfEmpty(v.notes), this.payload(), Number(v.cardTotal)), (closed) => {
      this.totalsForm.reset({ cardTotal: null, countedCash: null, notes: '' });
      this.justClosed.set(closed);
      this.current.set(null);
      this.toast.show(this.i18n.t('shift.closed'));
    });
  }

  private run(req: ReturnType<ShiftApi['open']>, done: (s: Shift) => void): void {
    this.busy.set(true);
    this.formError.set(null);
    this.serverErrors.set({});
    req.subscribe({
      next: (s) => {
        this.busy.set(false);
        done(s);
      },
      error: (e: unknown) => {
        const p = toProblem(e);
        this.busy.set(false);
        this.serverErrors.set(p.errors ?? {});
        this.formError.set(p.title);
        if (!this.sheet()) this.toast.show(p.title);
      },
    });
  }
}
