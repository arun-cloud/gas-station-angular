import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { BankAccount, OpenBill, SupplierPaymentDetail } from '../../core/api/models';
import { FORMAT_PIPES } from '../../core/format/format';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadable, loadableFor } from '../../shared/ui/loadable';
import { Sheet } from '../../shared/ui/sheet';
import { PurchasingApi } from '../purchasing/purchasing-api';
import { SheetState } from '../purchasing/sheet-state';
import { money, owedByOtherBranches, spreadOldestFirst } from './payment-math';
import { TreasuryApi } from './treasury-api';

interface Row { bill: OpenBill; on: boolean; amount: number }

/**
 * Pays a supplier from the current branch: one payment over any of the supplier's open bills, in any branch the user
 * can see. Bills of other branches are shown with their branch; that branch will owe this one its share.
 */
@Component({
  selector: 'app-pay-supplier',
  imports: [ReactiveFormsModule, TranslatePipe, Sheet, FieldError, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './pay-supplier.html',
  styleUrls: ['../purchasing/purchasing.scss', './treasury.scss'],
})
export class PaySupplier {
  private readonly treasury = inject(TreasuryApi);
  private readonly purchasing = inject(PurchasingApi);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);

  readonly open = input(false);
  /** Supplier to start with, e.g. from a bill's Pay button. */
  readonly supplierId = input<string | null>(null);
  /** Bill to tick first. */
  readonly billId = input<string | null>(null);
  readonly closed = output<void>();
  readonly paid = output<SupplierPaymentDetail>();

  protected readonly sheet = new SheetState();
  protected readonly suppliers = loadable(() => this.purchasing.suppliers({ active: true }));
  protected readonly methods = loadable(() => this.purchasing.paymentMethods());
  protected readonly picked = signal<string>('');
  protected readonly statement = loadableFor(() => (this.open() && this.picked() ? this.picked() : null), (id) => this.treasury.statement(id));
  protected readonly accounts = loadableFor(
    () => (this.open() ? this.session.branch()?.id ?? null : null),
    (b) => this.treasury.accounts(b),
  );
  protected readonly activeAccounts = computed<BankAccount[]>(() => (this.accounts.value() ?? []).filter((a) => a.isActive));
  protected readonly rows = signal<Row[]>([]);

  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly form = this.fb.group({
    spread: [null as number | null, Validators.min(0.01)],
    method: ['BANK_TRANSFER', Validators.required],
    bankAccountId: [''],
    paidAt: [''],
    reference: ['', Validators.maxLength(50)],
    note: ['', Validators.maxLength(300)],
  });
  protected readonly method = signal('BANK_TRANSFER');
  protected readonly isCash = computed(() => this.method() === 'CASH');

  protected readonly total = computed(() => money(this.rows().filter((r) => r.on).reduce((s, r) => s + (Number(r.amount) || 0), 0)));
  protected readonly owed = computed(() => {
    const branch = this.session.branch();
    if (!branch) return [];
    const owed = owedByOtherBranches(this.rows().filter((r) => r.on).map((r) => ({ branchId: r.bill.branchId, amount: Number(r.amount) || 0 })), branch.id);
    return [...owed].map(([id, amount]) => {
      const bill = this.rows().find((r) => r.bill.branchId === id)!.bill;
      return { name: this.i18n.localName({ name: bill.branchName, nameAr: bill.branchNameAr }), amount };
    });
  });

  constructor() {
    this.form.controls.method.valueChanges.subscribe((m) => this.method.set(m));
    // Opening the sheet starts from the preset supplier and bill.
    effect(() => {
      if (!this.open()) return;
      const sid = this.supplierId();
      untracked(() => {
        this.sheet.reset();
        this.form.reset({ method: 'BANK_TRANSFER', spread: null });
        this.method.set('BANK_TRANSFER');
        this.rows.set([]);
        this.picked.set(sid ?? '');
      });
    });
    // New statement: one row per open bill, the preset bill ticked in full.
    effect(() => {
      const st = this.statement.value();
      if (!st || st.supplier.id !== this.picked()) return;
      const preset = untracked(() => this.billId());
      this.rows.set(st.openBills.map((bill) => ({ bill, on: bill.id === preset, amount: bill.id === preset ? bill.balance : 0 })));
    });
    // The only active account is picked for the user.
    effect(() => {
      const list = this.activeAccounts();
      if (list.length === 1 && !this.form.controls.bankAccountId.value) this.form.controls.bankAccountId.setValue(list[0].id);
    });
  }

  protected pickSupplier(id: string): void {
    this.rows.set([]);
    this.picked.set(id);
  }

  protected toggle(i: number, on: boolean): void {
    this.rows.update((rows) => rows.map((r, k) => (k === i ? { ...r, on, amount: on ? (r.amount || r.bill.balance) : 0 } : r)));
  }

  protected setAmount(i: number, value: string): void {
    const amount = money(Math.min(Number(value) || 0, this.rows()[i].bill.balance));
    this.rows.update((rows) => rows.map((r, k) => (k === i ? { ...r, amount, on: amount > 0 } : r)));
  }

  /** Spreads the typed amount over the bills, oldest due first. */
  protected spread(): void {
    const amount = Number(this.form.controls.spread.value) || 0;
    const parts = spreadOldestFirst(this.rows().map((r) => ({ id: r.bill.id, balance: r.bill.balance })), amount);
    this.rows.update((rows) => rows.map((r) => ({ ...r, on: parts.has(r.bill.id), amount: parts.get(r.bill.id) ?? 0 })));
  }

  protected branchLabel(b: OpenBill): string {
    return this.i18n.localName({ name: b.branchName, nameAr: b.branchNameAr });
  }

  protected submit(): void {
    const branch = this.session.branch();
    const supplier = this.picked();
    if (!branch || !supplier || !readyToSubmit(this.form)) return;
    const allocations = this.rows().filter((r) => r.on && r.amount > 0).map((r) => ({ invoiceId: r.bill.id, amount: money(r.amount) }));
    if (!allocations.length) {
      this.sheet.formError.set(this.i18n.t('pay.pickBills'));
      return;
    }
    const v = this.form.getRawValue();
    this.sheet.run(this.treasury.pay({
      supplierId: supplier, branchId: branch.id, method: v.method, bankAccountId: this.isCash() ? null : v.bankAccountId || null,
      paidAt: v.paidAt ? new Date(v.paidAt).toISOString() : null, reference: nullIfEmpty(v.reference), note: nullIfEmpty(v.note), allocations,
    }), (p) => this.paid.emit(p));
  }
}
