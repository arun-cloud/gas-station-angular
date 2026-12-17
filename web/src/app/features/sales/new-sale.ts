import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiService, toProblem } from '../../core/api/api.service';
import { Dispenser, Nozzle, PriceBoardRow, Sale, SalePaymentRequest } from '../../core/api/models';
import { FORMAT_PIPES } from '../../core/format/format';
import { EnumLabelPipe, I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { BranchRequired } from '../../core/state/branch-required';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { ServerErrors, nullIfEmpty } from '../../shared/ui/form-utils';
import { loadable, loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { SalesApi } from './sales-api';
import { previewSale } from './sale-math';
import { ShiftApi } from '../shift/shift-api';

type Mode = 'amount' | 'litres';

/** Quick amounts in the company currency, the notes drivers hand over most. */
const PRESETS: readonly number[] = [10, 20, 50, 100, 200];

@Component({
  selector: 'app-new-sale',
  imports: [ReactiveFormsModule, RouterLink, TranslatePipe, EnumLabelPipe, PageHeader, StateView, Sheet, FieldError, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './new-sale.html',
  styleUrl: './new-sale.scss',
})
export class NewSale {
  private readonly api = inject(ApiService);
  private readonly sales = inject(SalesApi);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly presets = PRESETS;

  private readonly branchId = computed(() => this.session.branch()?.id ?? null);
  protected readonly pumps = loadableFor(this.branchId, (id) => this.api.get<Dispenser[]>('/api/dispensers', { branchId: id }));
  protected readonly board = loadableFor(this.branchId, (id) => this.api.get<PriceBoardRow[]>('/api/fuel-prices/board', { branchId: id }));
  protected readonly methods = loadable(() => this.sales.paymentMethods());
  private readonly shiftApi = inject(ShiftApi);
  protected readonly shift = loadableFor(this.branchId, (id) => this.shiftApi.current(id));
  /** True when the company requires a shift and none is open: the till cannot record. */
  protected readonly blockedByShift = computed(() =>
    !!this.session.settings()?.requireOpenShiftForSales && this.shift.status() === 'ready' && !this.shift.value());

  protected readonly sellable = computed(() =>
    (this.pumps.value() ?? []).filter((p) => p.isActive && p.nozzles.some((n) => n.isActive)));
  protected readonly noPumps = computed(() => this.pumps.status() === 'ready' && this.sellable().length === 0);

  protected readonly pumpId = signal<string | null>(null);
  protected readonly nozzleId = signal<string | null>(null);
  protected readonly mode = signal<Mode>('amount');
  protected readonly entry = signal<string>('');
  protected readonly method = signal<string>('CASH');
  protected readonly split = signal(false);
  protected readonly splitMethod = signal<string>('MADA');
  protected readonly splitAmount = signal<string>('');
  protected readonly taxInvoice = signal(false);

  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});
  protected readonly done = signal<Sale | null>(null);
  /** One id per sale being drafted; reused if the cashier presses "Record" again after a network error. */
  private clientReference = crypto.randomUUID();

  protected readonly customer = inject(FormBuilder).nonNullable.group({
    name: ['', [Validators.maxLength(200)]],
    vatNumber: ['', [Validators.pattern(/^3\d{13}3$/)]],
    // Buyer national address: ZATCA phase 2 clears tax invoices only with it.
    street: ['', [Validators.maxLength(200)]],
    buildingNumber: ['', [Validators.pattern(/^[0-9]{4}$/)]],
    district: ['', [Validators.maxLength(100)]],
    city: ['', [Validators.maxLength(100)]],
    postalCode: ['', [Validators.pattern(/^[0-9]{5}$/)]],
  });

  protected readonly pump = computed(() => this.sellable().find((p) => p.id === this.pumpId()) ?? null);
  protected readonly nozzle = computed<Nozzle | null>(() => this.pump()?.nozzles.find((n) => n.id === this.nozzleId()) ?? null);
  protected readonly price = computed(() => {
    const n = this.nozzle();
    return n ? this.priceOf(n) : null;
  });
  protected readonly value = computed(() => {
    const v = Number(this.entry().replace(',', '.'));
    return Number.isFinite(v) ? v : 0;
  });
  protected readonly preview = computed(() => {
    const s = this.session.settings();
    const p = this.price();
    return s && p ? previewSale(this.mode(), this.value(), p, s.vatRate, s.pricesIncludeVat) : null;
  });
  protected readonly splitRest = computed(() => {
    const total = this.preview()?.total ?? 0;
    const first = Number(this.splitAmount()) || 0;
    return Math.round((total - first) * 100) / 100;
  });
  protected readonly canRecord = computed(() =>
    !!this.nozzle() && !!this.preview() && !this.busy() && !this.blockedByShift()
    && (!this.split() || (this.splitRest() > 0 && (Number(this.splitAmount()) || 0) > 0 && this.splitMethod() !== this.method())));

  protected priceOf(n: Nozzle): number | null {
    return this.board.value()?.find((r) => r.fuelProduct.id === n.fuelProduct.id)?.current?.pricePerLitre ?? null;
  }

  protected pickPump(p: Dispenser): void {
    this.pumpId.set(p.id);
    const active = p.nozzles.filter((n) => n.isActive);
    this.nozzleId.set(active.length === 1 ? active[0].id : null);
    this.formError.set(null);
  }

  protected pickNozzle(n: Nozzle): void {
    this.nozzleId.set(n.id);
    this.formError.set(null);
  }

  protected setMode(m: Mode): void {
    this.mode.set(m);
    this.entry.set('');
  }

  protected preset(v: number): void {
    this.mode.set('amount');
    this.entry.set(String(v));
  }

  protected onEntry(raw: string): void {
    // Keep what the cashier typed, minus anything that is not part of a decimal number.
    this.entry.set(raw.replace(/[^\d.,]/g, ''));
  }

  protected record(): void {
    const n = this.nozzle();
    const preview = this.preview();
    const branchId = this.branchId();
    if (!n || !preview || !branchId || !this.canRecord()) return;
    if (this.taxInvoice()) {
      this.customer.markAllAsTouched();
      if (this.customer.invalid || !this.customer.controls.vatNumber.value || !this.customer.controls.name.value.trim()) {
        if (!this.customer.controls.name.value.trim()) this.customer.controls.name.setErrors({ required: true });
        if (!this.customer.controls.vatNumber.value) this.customer.controls.vatNumber.setErrors({ required: true });
        return;
      }
    }

    const payments: SalePaymentRequest[] = this.split()
      ? [
          { method: this.method(), amount: Number(this.splitAmount()), reference: null },
          { method: this.splitMethod(), amount: this.splitRest(), reference: null },
        ]
      : [{ method: this.method(), amount: preview.total, reference: null }];

    const c = this.customer.getRawValue();
    this.busy.set(true);
    this.formError.set(null);
    this.serverErrors.set({});
    this.sales.create({
      branchId,
      clientReference: this.clientReference,
      lines: [{ nozzleId: n.id, quantity: this.mode() === 'litres' ? this.value() : null, amount: this.mode() === 'amount' ? this.value() : null }],
      payments,
      customerName: this.taxInvoice() ? nullIfEmpty(c.name) : null,
      customerVatNumber: this.taxInvoice() ? nullIfEmpty(c.vatNumber) : null,
      customerAddress: this.taxInvoice() && (c.street || c.buildingNumber || c.district || c.city || c.postalCode)
        ? { street: nullIfEmpty(c.street), buildingNumber: nullIfEmpty(c.buildingNumber), district: nullIfEmpty(c.district),
            city: nullIfEmpty(c.city), postalCode: nullIfEmpty(c.postalCode) }
        : null,
    }).subscribe({
      next: (sale) => {
        this.busy.set(false);
        this.done.set(sale);
      },
      error: (e: unknown) => {
        const p = toProblem(e);
        this.busy.set(false);
        this.serverErrors.set(p.errors ?? {});
        this.formError.set(p.status === 0 ? this.i18n.t('sales.offline') : p.title);
      },
    });
  }

  /** Clears the draft for the next car, keeping the pump selected (the next car often uses the same lane). */
  protected next(): void {
    this.done.set(null);
    this.entry.set('');
    this.split.set(false);
    this.splitAmount.set('');
    this.taxInvoice.set(false);
    this.customer.reset();
    this.clientReference = crypto.randomUUID();
    this.pumps.reload();
  }

  protected methodName(code: string): string {
    const m = this.methods.value()?.find((x) => x.code === code);
    return m ? this.i18n.localName(m) : code;
  }
}
