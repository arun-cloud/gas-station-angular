import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Observable, map } from 'rxjs';
import { ApiService, toProblem } from '../../core/api/api.service';
import { Dispenser, DispenserStatus, FuelProduct, Nozzle, Tank } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { FORMAT_PIPES } from '../../core/format/format';
import { EnumLabelPipe, I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { BranchRequired } from '../../core/state/branch-required';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { ServerErrors, nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadable, loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';

type Editing =
  | { kind: 'tank'; tank: Tank | null }
  | { kind: 'pump'; pump: Dispenser | null }
  | { kind: 'nozzle'; pump: Dispenser; nozzle: Nozzle | null };

const STATUSES: readonly DispenserStatus[] = ['Idle', 'InUse', 'Maintenance', 'Offline'];

@Component({
  selector: 'app-station',
  imports: [ReactiveFormsModule, TranslatePipe, EnumLabelPipe, PageHeader, StateView, Sheet, FieldError, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './station.html',
  styleUrl: './station.scss',
})
export class Station {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly auth = inject(AuthService);
  protected readonly statuses = STATUSES;

  private readonly branchId = computed(() => this.session.branch()?.id ?? null);
  protected readonly tanks = loadableFor(this.branchId, (id) => this.api.get<Tank[]>('/api/tanks', { branchId: id }));
  protected readonly pumps = loadableFor(this.branchId, (id) => this.api.get<Dispenser[]>('/api/dispensers', { branchId: id }));
  protected readonly fuels = loadable(() => this.api.get<FuelProduct[]>('/api/fuel-products'));
  protected readonly noTanks = computed(() => this.tanks.status() === 'ready' && !this.tanks.value()?.length);
  protected readonly noPumps = computed(() => this.pumps.status() === 'ready' && !this.pumps.value()?.length);

  protected readonly editing = signal<Editing | null>(null);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});

  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly tankForm = this.fb.group({
    number: [1, [Validators.required, Validators.min(1), Validators.max(99)]],
    fuelProductId: ['', Validators.required],
    capacity: [0, [Validators.required, Validators.min(1)]],
    minLevel: [0, [Validators.required, Validators.min(0)]],
    openingLevel: [0, [Validators.required, Validators.min(0)]],
  });
  protected readonly pumpForm = this.fb.group({
    number: [1, [Validators.required, Validators.min(1), Validators.max(99)]],
    model: [''],
    serialNumber: [''],
  });
  protected readonly nozzleForm = this.fb.group({
    number: [1, [Validators.required, Validators.min(1), Validators.max(12)]],
    tankId: ['', Validators.required],
    openingTotalizer: [0, [Validators.required, Validators.min(0)]],
  });

  protected readonly sheetTitle = computed(() => {
    const e = this.editing();
    if (!e) return '';
    switch (e.kind) {
      case 'tank': return e.tank ? this.i18n.t('station.editTank', { n: e.tank.number }) : this.i18n.t('station.newTank');
      case 'pump': return e.pump ? this.i18n.t('station.editPump', { n: e.pump.number }) : this.i18n.t('station.newPump');
      case 'nozzle': return e.nozzle ? this.i18n.t('station.editNozzle', { n: e.nozzle.number }) : this.i18n.t('station.newNozzle', { n: e.pump.number });
    }
  });

  protected editTank(tank: Tank | null): void {
    const next = (this.tanks.value() ?? []).reduce((m, t) => Math.max(m, t.number), 0) + 1;
    this.tankForm.reset(tank
      ? { number: tank.number, fuelProductId: tank.fuelProduct.id, capacity: tank.capacity, minLevel: tank.minLevel, openingLevel: tank.currentLevel }
      : { number: next, fuelProductId: this.fuels.value()?.[0]?.id ?? '', capacity: 0, minLevel: 0, openingLevel: 0 });
    if (tank) { this.tankForm.controls.fuelProductId.disable(); this.tankForm.controls.openingLevel.disable(); }
    else { this.tankForm.controls.fuelProductId.enable(); this.tankForm.controls.openingLevel.enable(); }
    this.open({ kind: 'tank', tank });
  }

  protected editPump(pump: Dispenser | null): void {
    const next = (this.pumps.value() ?? []).reduce((m, d) => Math.max(m, d.number), 0) + 1;
    this.pumpForm.reset(pump ? { number: pump.number, model: pump.model ?? '', serialNumber: pump.serialNumber ?? '' } : { number: next });
    this.open({ kind: 'pump', pump });
  }

  protected editNozzle(pump: Dispenser, nozzle: Nozzle | null): void {
    const next = pump.nozzles.reduce((m, n) => Math.max(m, n.number), 0) + 1;
    this.nozzleForm.reset(nozzle
      ? { number: nozzle.number, tankId: nozzle.tankId, openingTotalizer: nozzle.totalizerReading }
      : { number: next, tankId: this.tanks.value()?.[0]?.id ?? '', openingTotalizer: 0 });
    if (nozzle) this.nozzleForm.controls.openingTotalizer.disable(); else this.nozzleForm.controls.openingTotalizer.enable();
    this.open({ kind: 'nozzle', pump, nozzle });
  }

  protected save(): void {
    const e = this.editing();
    const branchId = this.branchId();
    if (!e || !branchId) return;
    let req: Observable<unknown>;
    if (e.kind === 'tank') {
      if (!readyToSubmit(this.tankForm)) return;
      const v = this.tankForm.getRawValue();
      req = e.tank
        ? this.api.put<Tank>(`/api/tanks/${e.tank.id}`, { number: v.number, capacity: v.capacity, minLevel: v.minLevel })
        : this.api.post<Tank>('/api/tanks', { branchId, ...v });
    } else if (e.kind === 'pump') {
      if (!readyToSubmit(this.pumpForm)) return;
      const v = this.pumpForm.getRawValue();
      const body = { branchId, number: v.number, model: nullIfEmpty(v.model), serialNumber: nullIfEmpty(v.serialNumber) };
      req = e.pump ? this.api.put(`/api/dispensers/${e.pump.id}`, body) : this.api.post('/api/dispensers', body);
    } else {
      if (!readyToSubmit(this.nozzleForm)) return;
      const v = this.nozzleForm.getRawValue();
      req = e.nozzle
        ? this.api.put(`/api/dispensers/nozzles/${e.nozzle.id}`, { number: v.number, tankId: v.tankId })
        : this.api.post(`/api/dispensers/${e.pump.id}/nozzles`, v);
    }
    this.busy.set(true);
    req.subscribe({
      next: () => this.done(e.kind === 'tank' ? 'tanks' : 'pumps'),
      error: (err: unknown) => this.fail(err),
    });
  }

  protected setStatus(pump: Dispenser, status: DispenserStatus): void {
    this.run(this.api.put(`/api/dispensers/${pump.id}/status`, { status }), 'pumps');
  }

  protected toggleTank(tank: Tank): void {
    this.run(this.api.put(`/api/tanks/${tank.id}/active`, { isActive: !tank.isActive }), 'tanks');
  }

  protected removeNozzle(n: Nozzle): void {
    this.run(this.api.put(`/api/dispensers/nozzles/${n.id}/active`, { isActive: false }), 'pumps');
  }

  protected removePump(pump: Dispenser): void {
    this.run(this.api.put(`/api/dispensers/${pump.id}/active`, { isActive: false }), 'pumps');
  }

  protected fuelName(f: FuelProduct): string {
    return this.i18n.localName(f);
  }

  protected tankLabel(t: Tank): string {
    return `${this.i18n.t('station.tank', { n: t.number })} · ${this.fuelName(t.fuelProduct)}`;
  }

  private run(req: Observable<unknown>, reload: 'tanks' | 'pumps'): void {
    req.pipe(map(() => undefined)).subscribe({
      next: () => {
        this.toast.show(this.i18n.t('common.saved'));
        (reload === 'tanks' ? this.tanks : this.pumps).reload();
      },
      error: (err: unknown) => this.toast.show(toProblem(err).title),
    });
  }

  private open(e: Editing): void {
    this.formError.set(null);
    this.serverErrors.set({});
    this.editing.set(e);
  }

  private done(reload: 'tanks' | 'pumps'): void {
    this.busy.set(false);
    this.editing.set(null);
    this.toast.show(this.i18n.t('common.saved'));
    (reload === 'tanks' ? this.tanks : this.pumps).reload();
  }

  private fail(err: unknown): void {
    const p = toProblem(err);
    this.serverErrors.set(p.errors ?? {});
    this.formError.set(p.title);
    this.busy.set(false);
  }
}
