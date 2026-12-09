import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { toObservable } from '@angular/core/rxjs-interop';
import { of, switchMap } from 'rxjs';
import { SupplierInvoice } from '../../core/api/models';
import { FORMAT_PIPES } from '../../core/format/format';
import { EnumLabelPipe, I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { TranslationKey } from '../../core/i18n/en';
import { BranchRequired } from '../../core/state/branch-required';
import { businessDayOf } from '../../core/state/business-day';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadable, loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { vatOn } from './order-math';
import { PurchasingApi } from './purchasing-api';
import { SheetState } from './sheet-state';

type View = 'open' | 'overdue' | 'paid' | 'all';
type Editing = { kind: 'invoice' } | { kind: 'pay'; invoice: SupplierInvoice } | { kind: 'cancel'; invoice: SupplierInvoice } | null;

/** What the branch owes suppliers: bills by due date, payments against them, and new bills. */
@Component({
  selector: 'app-payables',
  imports: [ReactiveFormsModule, TranslatePipe, EnumLabelPipe, PageHeader, StateView, Sheet, FieldError, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './payables.html',
  styleUrl: './purchasing.scss',
})
export class PayablesPage {
  private readonly api = inject(PurchasingApi);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);

  /** Purchase order id from the order page's "Record supplier invoice" link. */
  readonly order = input<string>();

  protected readonly view = signal<View>('open');
  protected readonly views: readonly View[] = ['open', 'overdue', 'paid', 'all'];
  protected readonly page = signal(1);
  protected readonly payables = loadableFor(
    () => (this.session.branch() ? { b: this.session.branch()!.id, v: this.view(), p: this.page() } : null),
    (q) => this.api.payables({
      branchId: q.b, page: q.p, overdue: q.v === 'overdue' ? true : undefined, open: q.v === 'open' ? true : undefined,
      status: q.v === 'paid' ? 'Paid' : '',
    }),
  );
  protected readonly empty = computed(() => this.payables.status() === 'ready' && !this.payables.value()?.invoices.items.length);
  protected readonly suppliers = loadable(() => this.api.suppliers({ active: true }));
  protected readonly methods = loadable(() => this.api.paymentMethods());

  protected readonly editing = signal<Editing>(null);
  /** The invoice being paid or cancelled. */
  protected readonly target = computed(() => {
    const e = this.editing();
    return e && e.kind !== 'invoice' ? e.invoice : null;
  });
  protected readonly sheet = new SheetState();
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly invoiceForm = this.fb.group({
    supplierId: ['', Validators.required],
    purchaseOrderId: [''],
    invoiceNumber: ['', [Validators.required, Validators.maxLength(50)]],
    invoiceDate: ['', Validators.required],
    dueDate: [''],
    netAmount: [null as number | null, [Validators.required, Validators.min(0.01)]],
    vatAmount: [null as number | null, [Validators.required, Validators.min(0)]],
    notes: ['', Validators.maxLength(500)],
  });
  protected readonly payForm = this.fb.group({
    amount: [0, [Validators.required, Validators.min(0.01)]],
    method: ['BANK_TRANSFER', Validators.required],
    paidAt: [''],
    reference: ['', Validators.maxLength(50)],
    note: ['', Validators.maxLength(300)],
  });
  protected readonly cancelForm = this.fb.group({ reason: ['', [Validators.required, Validators.maxLength(300)]] });

  private readonly pickedSupplier = signal('');
  protected readonly supplierOrders = loadableFor(
    () => (this.session.branch() && this.pickedSupplier() ? { b: this.session.branch()!.id, s: this.pickedSupplier() } : null),
    (q) => this.api.orders({ branchId: q.b, supplierId: q.s, page: 1 }),
  );
  protected readonly termsHint = computed(() => {
    const s = this.suppliers.value()?.items.find((x) => x.id === this.pickedSupplier());
    return s ? s.paymentTermsDays : null;
  });

  constructor() {
    this.invoiceForm.controls.supplierId.valueChanges.subscribe((id) => this.pickedSupplier.set(id));
    this.invoiceForm.controls.netAmount.valueChanges.subscribe((net) => {
      const vat = this.invoiceForm.controls.vatAmount;
      if (!vat.dirty) vat.setValue(vatOn(Number(net) || 0, this.session.settings()?.vatRate ?? 15), { emitEvent: false });
    });
    // Opened from a purchase order: start a bill for its supplier with the order picked.
    toObservable(this.order).pipe(switchMap((id) => (id ? this.api.order(id) : of(null)))).subscribe((po) => {
      if (!po) return;
      this.openInvoice();
      this.invoiceForm.patchValue({ supplierId: po.supplierId, purchaseOrderId: po.id, netAmount: po.netTotal });
      this.invoiceForm.controls.vatAmount.setValue(po.vatTotal);
    });
  }

  protected viewKey(v: View): TranslationKey {
    return `ap.view.${v}`;
  }

  protected setView(v: View): void {
    this.view.set(v);
    this.page.set(1);
  }

  protected statusClass(i: SupplierInvoice): string {
    if (i.isOverdue) return 'status status--halt';
    switch (i.status) {
      case 'Paid': return 'status status--go';
      case 'Cancelled': return 'status';
      default: return 'status status--wait';
    }
  }

  protected methodName(code: string): string {
    const m = (this.methods.value() ?? []).find((x) => x.code === code);
    return m ? this.i18n.localName(m) : code;
  }

  private today(): string {
    const s = this.session.settings();
    return s ? businessDayOf(new Date(), s.timeZone, s.businessDayCutoff) : new Date().toISOString().slice(0, 10);
  }

  protected openInvoice(): void {
    this.invoiceForm.reset({ invoiceDate: this.today() });
    this.sheet.reset();
    this.editing.set({ kind: 'invoice' });
  }

  protected openPay(invoice: SupplierInvoice): void {
    this.payForm.reset({ amount: invoice.balance, method: 'BANK_TRANSFER' });
    this.sheet.reset();
    this.editing.set({ kind: 'pay', invoice });
  }

  protected openCancel(invoice: SupplierInvoice): void {
    this.cancelForm.reset();
    this.sheet.reset();
    this.editing.set({ kind: 'cancel', invoice });
  }

  protected saveInvoice(): void {
    const b = this.session.branch();
    if (!b || !readyToSubmit(this.invoiceForm)) return;
    const v = this.invoiceForm.getRawValue();
    this.sheet.run(this.api.createInvoice({
      branchId: b.id, supplierId: v.supplierId, purchaseOrderId: v.purchaseOrderId || null, invoiceNumber: v.invoiceNumber.trim(),
      invoiceDate: v.invoiceDate, dueDate: v.dueDate || null, netAmount: Number(v.netAmount), vatAmount: Number(v.vatAmount),
      notes: nullIfEmpty(v.notes),
    }), () => this.done('ap.recorded'));
  }

  protected pay(invoice: SupplierInvoice): void {
    if (!readyToSubmit(this.payForm)) return;
    const v = this.payForm.getRawValue();
    this.sheet.run(this.api.pay(invoice.id, {
      amount: Number(v.amount), method: v.method, paidAt: v.paidAt ? new Date(v.paidAt).toISOString() : null,
      reference: nullIfEmpty(v.reference), note: nullIfEmpty(v.note),
    }), () => this.done('ap.paid'));
  }

  protected cancel(invoice: SupplierInvoice): void {
    if (!readyToSubmit(this.cancelForm)) return;
    this.sheet.run(this.api.cancelInvoice(invoice.id, this.cancelForm.getRawValue().reason.trim()), () => this.done('ap.cancelled'));
  }

  private done(key: 'ap.recorded' | 'ap.paid' | 'ap.cancelled'): void {
    this.editing.set(null);
    this.toast.show(this.i18n.t(key));
    this.payables.reload();
  }
}
