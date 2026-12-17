import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Expense, ExpensePaidFrom } from '../../core/api/models';
import { FORMAT_PIPES } from '../../core/format/format';
import { EnumLabelPipe, I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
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
import { PurchasingApi } from './purchasing-api';
import { SheetState } from './sheet-state';
import { TreasuryApi } from '../treasury/treasury-api';

/** First and last day of a "YYYY-MM" month. */
export function monthRange(month: string): { from: string; to: string } {
  const [y, m] = month.split('-').map(Number);
  const last = new Date(Date.UTC(y, m, 0)).getUTCDate();
  return { from: `${month}-01`, to: `${month}-${String(last).padStart(2, '0')}` };
}

/** Branch running costs for a month, by category, with the sheet to record one. */
@Component({
  selector: 'app-expenses',
  imports: [ReactiveFormsModule, TranslatePipe, EnumLabelPipe, PageHeader, StateView, Sheet, FieldError, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './expenses.html',
  styleUrl: './purchasing.scss',
})
export class ExpensesPage {
  private readonly api = inject(PurchasingApi);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);

  protected readonly today = computed(() => {
    const s = this.session.settings();
    return s ? businessDayOf(new Date(), s.timeZone, s.businessDayCutoff) : new Date().toISOString().slice(0, 10);
  });
  protected readonly month = signal(this.today().slice(0, 7));
  protected readonly category = signal('');
  protected readonly page = signal(1);
  protected readonly expenses = loadableFor(
    () => (this.session.branch() ? { b: this.session.branch()!.id, m: this.month(), c: this.category(), p: this.page() } : null),
    (q) => this.api.expenses({ branchId: q.b, ...monthRange(q.m), categoryCode: q.c, page: q.p }),
  );
  protected readonly empty = computed(() => this.expenses.status() === 'ready' && !this.expenses.value()?.items.items.length);
  protected readonly categories = loadable(() => this.api.categories());
  protected readonly maxCategory = computed(() => Math.max(1, ...(this.expenses.value()?.byCategory ?? []).map((c) => c.total)));

  protected readonly editing = signal<'new' | Expense | null>(null);
  protected readonly voiding = computed(() => {
    const e = this.editing();
    return e !== null && e !== 'new' ? e : null;
  });
  protected readonly sheet = new SheetState();
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly form = this.fb.group({
    categoryCode: ['', Validators.required],
    expenseDate: [''],
    description: ['', [Validators.required, Validators.maxLength(200)]],
    vendor: ['', Validators.maxLength(150)],
    total: [null as number | null, [Validators.required, Validators.min(0.01)]],
    vatAmount: [0, [Validators.required, Validators.min(0)]],
    paidFrom: ['Safe' as ExpensePaidFrom],
    bankAccountId: [''],
    reference: ['', Validators.maxLength(50)],
  });
  private readonly treasury = inject(TreasuryApi);
  /** Bank accounts a bank expense can be paid from, loaded when the new-expense sheet opens. */
  protected readonly accounts = loadableFor(
    () => (this.editing() === 'new' ? this.session.branch()?.id ?? null : null),
    (b) => this.treasury.accounts(b),
  );
  protected readonly activeAccounts = computed(() => (this.accounts.value() ?? []).filter((a) => a.isActive));
  protected readonly voidForm = this.fb.group({ reason: ['', [Validators.required, Validators.maxLength(300)]] });

  protected categoryName(code: string): string {
    const c = (this.categories.value() ?? []).find((x) => x.code === code);
    return c ? this.i18n.localName(c) : code;
  }

  protected setMonth(value: string): void {
    if (!value) return;
    this.month.set(value);
    this.page.set(1);
  }

  protected setCategory(code: string): void {
    this.category.set(code);
    this.page.set(1);
  }

  protected openNew(): void {
    this.form.reset({ categoryCode: this.categories.value()?.[0]?.code ?? '', expenseDate: this.today(), vatAmount: 0, paidFrom: 'Safe', bankAccountId: '' });
    this.sheet.reset();
    this.editing.set('new');
  }

  protected openVoid(e: Expense): void {
    this.voidForm.reset();
    this.sheet.reset();
    this.editing.set(e);
  }

  protected save(): void {
    const b = this.session.branch();
    if (!b || !readyToSubmit(this.form)) return;
    const v = this.form.getRawValue();
    this.sheet.run(this.api.createExpense({
      branchId: b.id, categoryCode: v.categoryCode, expenseDate: v.expenseDate || null, description: v.description.trim(),
      vendor: nullIfEmpty(v.vendor), total: Number(v.total), vatAmount: Number(v.vatAmount), paidFrom: v.paidFrom,
      reference: nullIfEmpty(v.reference), bankAccountId: v.paidFrom === 'Bank' ? v.bankAccountId || null : null,
    }), () => this.done('exp.saved'));
  }

  protected voidExpense(e: Expense): void {
    if (!readyToSubmit(this.voidForm)) return;
    this.sheet.run(this.api.voidExpense(e.id, this.voidForm.getRawValue().reason.trim()), () => this.done('exp.voided'));
  }

  private done(key: 'exp.saved' | 'exp.voided'): void {
    this.editing.set(null);
    this.toast.show(this.i18n.t(key));
    this.expenses.reload();
  }
}
