import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiService, toProblem } from '../../core/api/api.service';
import { Calibration, CalibrationDue, CalibrationDueState, PagedResult } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { FORMAT_PIPES } from '../../core/format/format';
import { EnumLabelPipe, I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { BranchRequired } from '../../core/state/branch-required';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { ServerErrors, nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';

function localNow(): string {
  const d = new Date();
  d.setMinutes(d.getMinutes() - d.getTimezoneOffset());
  return d.toISOString().slice(0, 16);
}

@Component({
  selector: 'app-calibration',
  imports: [ReactiveFormsModule, TranslatePipe, EnumLabelPipe, PageHeader, StateView, Sheet, FieldError, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './calibration.html',
  styleUrl: './calibration.scss',
})
export class CalibrationPage {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly auth = inject(AuthService);

  private readonly branchId = computed(() => this.session.branch()?.id ?? null);
  protected readonly due = loadableFor(this.branchId, (id) => this.api.get<CalibrationDue[]>('/api/calibrations/due', { branchId: id }));
  protected readonly history = loadableFor(this.branchId, (id) => this.api.get<PagedResult<Calibration>>('/api/calibrations', { branchId: id, pageSize: 50 }));
  protected readonly noNozzles = computed(() => this.due.status() === 'ready' && !this.due.value()?.length);
  protected readonly noHistory = computed(() => this.history.status() === 'ready' && !this.history.value()?.items.length);
  protected readonly tolerance = computed(() => this.session.settings()?.calibrationTolerancePercent ?? 0.5);

  protected readonly open = signal(false);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});

  protected readonly form = inject(FormBuilder).nonNullable.group({
    nozzleId: ['', Validators.required],
    calibratedAt: [localNow(), Validators.required],
    meterVolume: [20, [Validators.required, Validators.min(0.001)]],
    measuredVolume: [20, [Validators.required, Validators.min(0.001)]],
    performedBy: [''],
    certificateNumber: [''],
    nextDueOn: [''],
    notes: [''],
  });

  private readonly values = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });

  /** Live result so the tester sees pass or fail before saving. */
  protected readonly preview = computed(() => {
    const v = this.values();
    const meter = Number(v.meterVolume), measured = Number(v.measuredVolume);
    if (!(meter > 0 && measured > 0)) return null;
    const variance = ((meter - measured) / measured) * 100;
    return { variance: variance.toFixed(3), pass: Math.abs(variance) <= this.tolerance() };
  });

  protected stateClass(s: CalibrationDueState): string {
    return s === 'Ok' ? 'status status--go' : s === 'DueSoon' ? 'status status--wait' : 'status status--halt';
  }

  protected record(nozzleId: string | null): void {
    this.form.reset({ nozzleId: nozzleId ?? this.due.value()?.[0]?.nozzleId ?? '', calibratedAt: localNow(), meterVolume: 20, measuredVolume: 20 });
    this.formError.set(null);
    this.serverErrors.set({});
    this.open.set(true);
  }

  protected save(): void {
    if (!readyToSubmit(this.form)) return;
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.api.post<Calibration>('/api/calibrations', {
      nozzleId: v.nozzleId,
      calibratedAt: new Date(v.calibratedAt).toISOString(),
      meterVolume: v.meterVolume,
      measuredVolume: v.measuredVolume,
      performedBy: nullIfEmpty(v.performedBy),
      certificateNumber: nullIfEmpty(v.certificateNumber),
      nextDueOn: nullIfEmpty(v.nextDueOn),
      notes: nullIfEmpty(v.notes),
    }).subscribe({
      next: () => {
        this.busy.set(false);
        this.open.set(false);
        this.toast.show(this.i18n.t('cal.saved'));
        this.due.reload();
        this.history.reload();
      },
      error: (e: unknown) => {
        const p = toProblem(e);
        this.serverErrors.set(p.errors ?? {});
        this.formError.set(p.title);
        this.busy.set(false);
      },
    });
  }
}
