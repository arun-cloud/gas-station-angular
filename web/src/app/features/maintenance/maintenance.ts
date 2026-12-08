import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Observable } from 'rxjs';
import { ApiService, toProblem } from '../../core/api/api.service';
import { Dispenser, FaultSeverity, FaultStatus, MaintenanceLog, PagedResult, Tank } from '../../core/api/models';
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

type Filter = 'open' | 'Resolved' | '';
const SEVERITIES: readonly FaultSeverity[] = ['Low', 'Medium', 'High'];
const STATUSES: readonly FaultStatus[] = ['Open', 'InProgress', 'Resolved'];

/** Fault log: anyone on the forecourt reports, managers track the repair. */
@Component({
  selector: 'app-maintenance',
  imports: [ReactiveFormsModule, TranslatePipe, EnumLabelPipe, PageHeader, StateView, Sheet, FieldError, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './maintenance.html',
  styleUrl: './maintenance.scss',
})
export class MaintenancePage {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly auth = inject(AuthService);
  protected readonly severities = SEVERITIES;
  protected readonly statuses = STATUSES;

  private readonly branchId = computed(() => this.session.branch()?.id ?? null);
  protected readonly filter = signal<Filter>('open');
  protected readonly page = signal(1);
  protected readonly logs = loadableFor(
    () => (this.branchId() ? { b: this.branchId()!, s: this.filter(), p: this.page() } : null),
    (q) => this.api.get<PagedResult<MaintenanceLog>>('/api/maintenance', { branchId: q.b, status: q.s, page: q.p, pageSize: 25 }),
  );
  protected readonly pumps = loadableFor(this.branchId, (id) => this.api.get<Dispenser[]>('/api/dispensers', { branchId: id }));
  protected readonly tanks = loadableFor(this.branchId, (id) => this.api.get<Tank[]>('/api/tanks', { branchId: id }));
  protected readonly empty = computed(() => this.logs.status() === 'ready' && !this.logs.value()?.items.length);

  protected readonly editing = signal<MaintenanceLog | 'new' | null>(null);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});

  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly reportForm = this.fb.group({
    dispenserId: [''],
    tankId: [''],
    title: ['', [Validators.required, Validators.maxLength(150)]],
    description: ['', Validators.maxLength(2000)],
    severity: ['Medium' as FaultSeverity],
    pumpOutOfService: [false],
  });
  protected readonly updateForm = this.fb.group({
    status: ['Open' as FaultStatus],
    severity: ['Medium' as FaultSeverity],
    resolution: ['', Validators.maxLength(2000)],
    vendor: ['', Validators.maxLength(150)],
    cost: [null as number | null, Validators.min(0)],
  });

  protected setFilter(f: Filter): void {
    this.filter.set(f);
    this.page.set(1);
  }

  protected report(): void {
    this.reportForm.reset({ severity: 'Medium', pumpOutOfService: false });
    this.openSheet('new');
  }

  protected edit(log: MaintenanceLog): void {
    this.updateForm.reset({ status: log.status, severity: log.severity, resolution: log.resolution ?? '', vendor: log.vendor ?? '', cost: log.cost });
    this.openSheet(log);
  }

  private openSheet(target: MaintenanceLog | 'new'): void {
    this.formError.set(null);
    this.serverErrors.set({});
    this.editing.set(target);
  }

  protected saveReport(): void {
    const b = this.branchId();
    if (!b || !readyToSubmit(this.reportForm)) return;
    const v = this.reportForm.getRawValue();
    if (v.pumpOutOfService && !v.dispenserId) {
      this.reportForm.controls.dispenserId.setErrors({ required: true });
      this.reportForm.controls.dispenserId.markAsTouched();
      return;
    }
    this.submit(this.api.post<MaintenanceLog>('/api/maintenance', {
      branchId: b, dispenserId: v.dispenserId || null, tankId: v.tankId || null, title: v.title.trim(),
      description: nullIfEmpty(v.description), severity: v.severity, pumpOutOfService: v.pumpOutOfService,
    }), 'maint.reported');
  }

  protected saveUpdate(log: MaintenanceLog): void {
    if (!readyToSubmit(this.updateForm)) return;
    const v = this.updateForm.getRawValue();
    if (v.status === 'Resolved' && !v.resolution.trim()) {
      this.updateForm.controls.resolution.setErrors({ required: true });
      this.updateForm.controls.resolution.markAsTouched();
      return;
    }
    this.submit(this.api.put<MaintenanceLog>(`/api/maintenance/${log.id}`, {
      status: v.status, severity: v.severity, resolution: nullIfEmpty(v.resolution), vendor: nullIfEmpty(v.vendor),
      cost: v.cost === null || (v.cost as unknown) === '' ? null : Number(v.cost),
    }), 'common.saved');
  }

  protected asLog(e: MaintenanceLog | 'new' | null): MaintenanceLog | null {
    return e && e !== 'new' ? e : null;
  }

  private submit(req: Observable<MaintenanceLog>, done: 'maint.reported' | 'common.saved'): void {
    this.busy.set(true);
    this.formError.set(null);
    req.subscribe({
      next: () => {
        this.busy.set(false);
        this.editing.set(null);
        this.toast.show(this.i18n.t(done));
        this.logs.reload();
        this.pumps.reload();
      },
      error: (e: unknown) => {
        const p = toProblem(e);
        this.busy.set(false);
        this.serverErrors.set(p.errors ?? {});
        this.formError.set(p.title);
      },
    });
  }
}
