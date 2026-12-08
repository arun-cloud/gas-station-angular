import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiService, toProblem } from '../../core/api/api.service';
import { FuelPrice, FuelProduct, PagedResult, PriceBoardRow } from '../../core/api/models';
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

@Component({
  selector: 'app-prices',
  imports: [ReactiveFormsModule, TranslatePipe, PageHeader, StateView, Sheet, FieldError, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './prices.html',
  styleUrl: './prices.scss',
})
export class Prices {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly auth = inject(AuthService);

  private readonly branchId = computed(() => this.session.branch()?.id ?? null);
  protected readonly historyFuel = signal<string>('');
  protected readonly board = loadableFor(this.branchId, (id) => this.api.get<PriceBoardRow[]>('/api/fuel-prices/board', { branchId: id }));
  protected readonly history = loadableFor(
    () => (this.branchId() ? { b: this.branchId()!, f: this.historyFuel() } : null),
    (k) => this.api.get<PagedResult<FuelPrice>>('/api/fuel-prices', { branchId: k.b, fuelProductId: k.f, pageSize: 50 }),
  );
  protected readonly fuelsById = computed(() => new Map((this.board.value() ?? []).map((r) => [r.fuelProduct.id, r.fuelProduct])));
  protected readonly noHistory = computed(() => this.history.status() === 'ready' && !this.history.value()?.items.length);

  protected readonly open = signal(false);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});
  protected readonly branchIds = signal<ReadonlySet<string>>(new Set());

  protected readonly form = inject(FormBuilder).nonNullable.group({
    fuelProductId: ['', Validators.required],
    pricePerLitre: [0, [Validators.required, Validators.min(0.001), Validators.max(999)]],
    startMode: ['now' as 'now' | 'later'],
    effectiveFrom: [''],
    note: ['', Validators.maxLength(300)],
  });

  protected fuelName(f: FuelProduct | undefined): string {
    return f ? this.i18n.localName(f) : '—';
  }

  protected openFor(row: PriceBoardRow | null): void {
    this.form.reset({
      fuelProductId: row?.fuelProduct.id ?? this.board.value()?.[0]?.fuelProduct.id ?? '',
      pricePerLitre: row?.current?.pricePerLitre ?? 0,
      startMode: 'now',
    });
    this.branchIds.set(new Set(this.branchId() ? [this.branchId()!] : []));
    this.formError.set(null);
    this.serverErrors.set({});
    this.open.set(true);
  }

  protected toggleBranch(id: string, on: boolean): void {
    const next = new Set(this.branchIds());
    if (on) next.add(id); else next.delete(id);
    this.branchIds.set(next);
  }

  protected save(): void {
    if (!readyToSubmit(this.form)) return;
    const v = this.form.getRawValue();
    if (v.startMode === 'later' && !v.effectiveFrom) {
      this.form.controls.effectiveFrom.setErrors({ required: true });
      return;
    }
    this.busy.set(true);
    this.api.post<FuelPrice[]>('/api/fuel-prices', {
      branchIds: [...this.branchIds()],
      fuelProductId: v.fuelProductId,
      pricePerLitre: v.pricePerLitre,
      // datetime-local is the device's local time; Date turns it into an exact instant.
      effectiveFrom: v.startMode === 'later' ? new Date(v.effectiveFrom).toISOString() : null,
      note: nullIfEmpty(v.note),
    }).subscribe({
      next: () => {
        this.busy.set(false);
        this.open.set(false);
        this.toast.show(this.i18n.t('prices.saved'));
        this.board.reload();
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

  protected cancelScheduled(p: FuelPrice): void {
    this.api.delete<void>(`/api/fuel-prices/${p.id}`).subscribe({
      next: () => {
        this.toast.show(this.i18n.t('prices.cancelled'));
        this.board.reload();
        this.history.reload();
      },
      error: (e: unknown) => this.toast.show(toProblem(e).title),
    });
  }

  protected stateOf(p: FuelPrice): 'scheduled' | 'inForce' | 'replaced' {
    if (p.isScheduled) return 'scheduled';
    const row = this.board.value()?.find((r) => r.fuelProduct.id === p.fuelProductId);
    return row?.current?.id === p.id ? 'inForce' : 'replaced';
  }
}
