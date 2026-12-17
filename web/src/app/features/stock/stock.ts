import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Observable } from 'rxjs';
import { ApiService, toProblem } from '../../core/api/api.service';
import { FuelDelivery, PagedResult, PurchaseOrderListItem, Tank, TankDip, TankOutlook } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { FORMAT_PIPES } from '../../core/format/format';
import { I18nService, TranslatePipe, countForm } from '../../core/i18n/i18n.service';
import { BranchRequired } from '../../core/state/branch-required';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { ServerErrors, nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadableFor } from '../../shared/ui/loadable';
import { PurchasingApi } from '../purchasing/purchasing-api';
import { TreasuryApi } from '../treasury/treasury-api';
import { wholeDays } from '../treasury/payment-math';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';

type Tab = 'dips' | 'deliveries';
type Editing = { kind: 'dip'; tank: Tank } | { kind: 'delivery'; tank: Tank } | null;

/** Tank stock: book level per tank, dips against it, and fuel received from tankers. */
@Component({
  selector: 'app-stock',
  imports: [ReactiveFormsModule, TranslatePipe, PageHeader, StateView, Sheet, FieldError, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './stock.html',
  styleUrl: './stock.scss',
})
export class StockPage {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly auth = inject(AuthService);

  private readonly branchId = computed(() => this.session.branch()?.id ?? null);
  protected readonly tanks = loadableFor(this.branchId, (id) => this.api.get<Tank[]>('/api/tanks', { branchId: id }));
  /** Days until each tank reaches its reorder level, from recent sales. */
  private readonly treasury = inject(TreasuryApi);
  protected readonly outlook = loadableFor(this.branchId, (id) => this.treasury.outlook(id));
  protected outlookFor(tank: Tank): TankOutlook | null {
    return this.outlook.value()?.find((o) => o.tankId === tank.id) ?? null;
  }
  protected readonly days = wholeDays;
  protected counted(base: 'stock.reorderIn' | 'stock.emptyIn' | 'stock.roughGuide', n: number): string {
    return this.i18n.t(`${base}.${countForm(n)}`, { n });
  }
  protected readonly tab = signal<Tab>('dips');
  protected readonly page = signal(1);
  protected readonly dips = loadableFor(
    () => (this.branchId() && this.tab() === 'dips' ? { b: this.branchId()!, p: this.page() } : null),
    (q) => this.api.get<PagedResult<TankDip>>('/api/stock/dips', { branchId: q.b, page: q.p, pageSize: 20 }),
  );
  protected readonly deliveries = loadableFor(
    () => (this.branchId() && this.tab() === 'deliveries' ? { b: this.branchId()!, p: this.page() } : null),
    (q) => this.api.get<PagedResult<FuelDelivery>>('/api/stock/deliveries', { branchId: q.b, page: q.p, pageSize: 20 }),
  );
  private readonly purchasing = inject(PurchasingApi);
  /** Suppliers and open orders, only needed by managers receiving deliveries. */
  protected readonly suppliers = loadableFor(() => (this.auth.isManagerOrAdmin() ? 'active' : null), () => this.purchasing.suppliers({ active: true }));
  protected readonly openOrders = loadableFor(
    () => (this.branchId() && this.auth.isManagerOrAdmin() && this.editing()?.kind === 'delivery' ? this.branchId()! : null),
    (b) => this.purchasing.orders({ branchId: b, receivable: true, page: 1 }),
  );
  protected ordersFor(tank: Tank): PurchaseOrderListItem[] {
    return (this.openOrders.value()?.items ?? []).filter((o) => o.fuelCodes.split(', ').includes(tank.fuelProduct.code));
  }
  protected readonly noTanks = computed(() => this.tanks.status() === 'ready' && !this.tanks.value()?.length);
  protected readonly current = computed(() => (this.tab() === 'dips' ? this.dips : this.deliveries));
  protected readonly empty = computed(() => {
    const l = this.current();
    return l.status() === 'ready' && !(l.value() as PagedResult<unknown> | null)?.items.length;
  });
  protected readonly totalPages = computed(() => (this.current().value() as PagedResult<unknown> | null)?.totalPages ?? 0);

  protected readonly editing = signal<Editing>(null);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});

  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly dipForm = this.fb.group({
    measuredLitres: [0, [Validators.required, Validators.min(0)]],
    dipHeightMm: [null as number | null, Validators.min(0)],
    waterLitres: [0, [Validators.required, Validators.min(0)]],
    measuredAt: [''],
    adjustBook: [false],
    note: ['', Validators.maxLength(300)],
  });
  protected readonly deliveryForm = this.fb.group({
    deliveryNoteNumber: ['', [Validators.required, Validators.maxLength(50)]],
    noteLitres: [0, [Validators.required, Validators.min(1)]],
    receivedLitres: [0, [Validators.required, Validators.min(1)]],
    deliveredAt: [''],
    truckPlate: ['', Validators.maxLength(20)],
    driverName: ['', Validators.maxLength(100)],
    unitCost: [null as number | null, Validators.min(0.0001)],
    note: ['', Validators.maxLength(300)],
    purchaseOrderId: [''],
    supplierId: [''],
  });

  protected setTab(t: Tab): void {
    this.tab.set(t);
    this.page.set(1);
  }

  protected openDip(tank: Tank): void {
    this.dipForm.reset({ measuredLitres: Math.round(tank.currentLevel), waterLitres: 0, adjustBook: false });
    this.open({ kind: 'dip', tank });
  }

  protected openDelivery(tank: Tank): void {
    this.deliveryForm.reset();
    this.open({ kind: 'delivery', tank });
  }

  private open(e: Editing): void {
    this.formError.set(null);
    this.serverErrors.set({});
    this.editing.set(e);
  }

  protected dipVariance(tank: Tank): number {
    return (Number(this.dipForm.controls.measuredLitres.value) || 0) - tank.currentLevel;
  }

  protected receivedAfter(tank: Tank): number {
    return tank.currentLevel + (Number(this.deliveryForm.controls.receivedLitres.value) || 0);
  }

  protected saveDip(tank: Tank): void {
    if (!readyToSubmit(this.dipForm)) return;
    const v = this.dipForm.getRawValue();
    this.submit(this.api.post<TankDip>('/api/stock/dips', {
      tankId: tank.id, measuredLitres: v.measuredLitres, dipHeightMm: v.dipHeightMm === null ? null : Number(v.dipHeightMm),
      waterLitres: v.waterLitres, adjustBook: v.adjustBook, note: nullIfEmpty(v.note),
      measuredAt: v.measuredAt ? new Date(v.measuredAt).toISOString() : null,
    }), 'stock.dipSaved', 'dips');
  }

  protected saveDelivery(tank: Tank): void {
    if (!readyToSubmit(this.deliveryForm)) return;
    const v = this.deliveryForm.getRawValue();
    this.submit(this.api.post<FuelDelivery>('/api/stock/deliveries', {
      tankId: tank.id, deliveryNoteNumber: v.deliveryNoteNumber.trim(), noteLitres: v.noteLitres, receivedLitres: v.receivedLitres,
      deliveredAt: v.deliveredAt ? new Date(v.deliveredAt).toISOString() : null, truckPlate: nullIfEmpty(v.truckPlate),
      driverName: nullIfEmpty(v.driverName), unitCost: v.unitCost === null ? null : Number(v.unitCost), note: nullIfEmpty(v.note),
      purchaseOrderId: v.purchaseOrderId || null, supplierId: v.purchaseOrderId ? null : v.supplierId || null,
    }), 'stock.deliverySaved', 'deliveries');
  }

  private submit(req: Observable<unknown>, done: 'stock.dipSaved' | 'stock.deliverySaved', tab: Tab): void {
    this.busy.set(true);
    this.formError.set(null);
    req.subscribe({
      next: () => {
        this.busy.set(false);
        this.editing.set(null);
        this.toast.show(this.i18n.t(done));
        this.tanks.reload();
        if (this.tab() === tab) this.current().reload(); else this.setTab(tab);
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
