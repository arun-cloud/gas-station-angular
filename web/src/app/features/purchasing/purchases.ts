import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormArray, FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { PurchaseOrderStatus } from '../../core/api/models';
import { FORMAT_PIPES } from '../../core/format/format';
import { EnumLabelPipe, I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { BranchRequired } from '../../core/state/branch-required';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadable, loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { SalesApi } from '../sales/sales-api';
import { orderStatusClass, orderTotals, receivedShare } from './order-math';
import { PurchasingApi } from './purchasing-api';
import { SheetState } from './sheet-state';

const STATUSES: readonly PurchaseOrderStatus[] = ['Open', 'PartiallyReceived', 'Received', 'Cancelled'];

/** Fuel purchase orders for the branch, and the sheet to raise a new one. */
@Component({
  selector: 'app-purchases',
  imports: [ReactiveFormsModule, RouterLink, TranslatePipe, EnumLabelPipe, PageHeader, StateView, Sheet, FieldError, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './purchases.html',
  styleUrl: './purchasing.scss',
})
export class PurchasesPage {
  private readonly api = inject(PurchasingApi);
  private readonly sales = inject(SalesApi);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly statuses = STATUSES;
  protected readonly statusClass = orderStatusClass;
  protected readonly share = receivedShare;

  protected readonly status = signal<PurchaseOrderStatus | ''>('');
  protected readonly page = signal(1);
  protected readonly orders = loadableFor(
    () => (this.session.branch() ? { b: this.session.branch()!.id, s: this.status(), p: this.page() } : null),
    (q) => this.api.orders({ branchId: q.b, status: q.s, page: q.p }),
  );
  protected readonly empty = computed(() => this.orders.status() === 'ready' && !this.orders.value()?.items.length);
  protected readonly suppliers = loadable(() => this.api.suppliers({ active: true }));
  protected readonly fuels = loadable(() => this.sales.fuels());
  protected readonly activeFuels = computed(() => (this.fuels.value() ?? []).filter((f) => f.isActive));

  protected readonly sheetOpen = signal(false);
  protected readonly sheet = new SheetState();
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly form = this.fb.group({
    supplierId: ['', Validators.required],
    expectedOn: [''],
    notes: ['', Validators.maxLength(500)],
    lines: this.fb.array([this.line()]),
  });
  private readonly linesValue = signal(this.form.controls.lines.getRawValue());
  protected readonly totals = computed(() => orderTotals(this.linesValue(), this.session.settings()?.vatRate ?? 15));

  constructor() {
    this.form.controls.lines.valueChanges.subscribe(() => this.linesValue.set(this.form.controls.lines.getRawValue()));
    // "Create order" on Fuel to order comes here with the fuel and the litres. Opens once, when the fuels are known.
    const q = inject(ActivatedRoute).snapshot.queryParamMap;
    const wanted = q.get('fuel');
    if (wanted) {
      const open = effect(() => {
        if (!this.activeFuels().some((f) => f.id === wanted)) return;
        open.destroy();
        untracked(() => {
          this.openNew(wanted, Number(q.get('litres')) || null);
          void this.router.navigate([], { queryParams: {}, replaceUrl: true });
        });
      });
    }
  }

  private line(fuelProductId = '', litres: number | null = null) {
    return this.fb.group({
      fuelProductId: [fuelProductId, Validators.required],
      orderedLitres: [litres, [Validators.required, Validators.min(1)]],
      unitCost: [null as number | null, [Validators.required, Validators.min(0.0001)]],
    });
  }

  protected get lines(): FormArray<ReturnType<PurchasesPage['line']>> {
    return this.form.controls.lines;
  }

  protected fuelName(codes: string): string {
    const all = this.fuels.value() ?? [];
    return codes.split(', ').filter(Boolean).map((c) => {
      const f = all.find((x) => x.code === c);
      return f ? this.i18n.localName(f) : c;
    }).join(this.i18n.lang() === 'ar' ? '، ' : ', ');
  }

  protected setStatus(s: PurchaseOrderStatus | ''): void {
    this.status.set(s);
    this.page.set(1);
  }

  protected openNew(fuelId = this.activeFuels()[0]?.id ?? '', litres: number | null = null): void {
    this.lines.clear();
    this.lines.push(this.line(fuelId, litres));
    this.form.reset({ supplierId: '', expectedOn: '', notes: '', lines: this.lines.getRawValue() });
    this.sheet.reset();
    this.sheetOpen.set(true);
  }

  protected addLine(): void {
    const used = new Set(this.lines.getRawValue().map((l) => l.fuelProductId));
    this.lines.push(this.line(this.activeFuels().find((f) => !used.has(f.id))?.id ?? ''));
  }

  protected removeLine(i: number): void {
    if (this.lines.length > 1) this.lines.removeAt(i);
  }

  protected save(): void {
    const b = this.session.branch();
    if (!b || !readyToSubmit(this.form)) return;
    const v = this.form.getRawValue();
    this.sheet.run(this.api.createOrder({
      branchId: b.id, supplierId: v.supplierId, expectedOn: v.expectedOn || null, notes: nullIfEmpty(v.notes),
      lines: v.lines.map((l) => ({ fuelProductId: l.fuelProductId, orderedLitres: Number(l.orderedLitres), unitCost: Number(l.unitCost) })),
    }), (po) => {
      this.sheetOpen.set(false);
      this.toast.show(this.i18n.t('po.created', { n: po.number }));
      void this.router.navigate(['/purchases', po.id]);
    });
  }
}
