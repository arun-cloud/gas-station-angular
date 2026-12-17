import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { BankAccount, BankEntryKind } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { FORMAT_PIPES } from '../../core/format/format';
import { TranslationKey } from '../../core/i18n/en';
import { EnumLabelPipe, I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { BranchRequired } from '../../core/state/branch-required';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { SheetState } from '../purchasing/sheet-state';
import { TreasuryApi } from './treasury-api';

const KINDS: readonly BankEntryKind[] = [
  'OpeningBalance', 'Deposit', 'CardSettlement', 'SupplierPayment', 'Expense', 'TransferIn', 'TransferOut', 'Withdrawal', 'BankCharge',
  'OtherIn', 'OtherOut', 'Reversal',
];
/** Lines entered by hand from the bank statement; the rest are written by deposits, payments, expenses and transfers. */
const MANUAL: readonly BankEntryKind[] = ['CardSettlement', 'Withdrawal', 'BankCharge', 'OtherIn', 'OtherOut'];

type Editing = { kind: 'entry' } | { kind: 'new' } | { kind: 'edit'; account: BankAccount } | null;

/** Bank book: the branch's accounts with live balances, and each account's ledger. */
@Component({
  selector: 'app-bank',
  imports: [ReactiveFormsModule, TranslatePipe, EnumLabelPipe, PageHeader, StateView, Sheet, FieldError, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './bank.html',
  styleUrls: ['../purchasing/purchasing.scss', './treasury.scss'],
})
export class BankPage {
  private readonly api = inject(TreasuryApi);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly auth = inject(AuthService);
  protected readonly kinds = KINDS;
  protected readonly manual = MANUAL;

  protected readonly accounts = loadableFor(() => this.session.branch()?.id ?? null, (b) => this.api.accounts(b));
  protected readonly selectedId = signal<string | null>(null);
  protected readonly selected = computed(() => {
    const list = this.accounts.value() ?? [];
    return list.find((a) => a.id === this.selectedId()) ?? list[0] ?? null;
  });
  protected readonly total = computed(() => (this.accounts.value() ?? []).filter((a) => a.isActive).reduce((s, a) => s + a.balance, 0));
  protected readonly noAccounts = computed(() => this.accounts.status() === 'ready' && !this.accounts.value()?.length);

  protected readonly kind = signal<BankEntryKind | ''>('');
  protected readonly page = signal(1);
  protected readonly book = loadableFor(
    () => (this.selected() ? { id: this.selected()!.id, k: this.kind(), p: this.page() } : null),
    (q) => this.api.book(q.id, { kind: q.k, page: q.p }),
  );
  protected readonly emptyBook = computed(() => this.book.status() === 'ready' && !this.book.value()?.entries.items.length);

  protected readonly editing = signal<Editing>(null);
  protected readonly sheet = new SheetState();
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly entryForm = this.fb.group({
    kind: ['CardSettlement' as BankEntryKind, Validators.required],
    amount: [null as number | null, [Validators.required, Validators.min(0.01)]],
    occurredAt: [''],
    reference: ['', Validators.maxLength(50)],
    note: ['', Validators.maxLength(300)],
  });
  protected readonly accountForm = this.fb.group({
    bankName: ['', [Validators.required, Validators.maxLength(100)]],
    accountName: ['', [Validators.required, Validators.maxLength(100)]],
    accountNumber: ['', Validators.maxLength(34)],
    openingBalance: [0],
    openingDate: [''],
    isActive: [true],
  });
  protected readonly entryKind = signal<BankEntryKind>('CardSettlement');
  protected readonly hintKey = computed(() => `bank.hint.${this.entryKind()}` as TranslationKey);

  constructor() {
    this.entryForm.controls.kind.valueChanges.subscribe((k) => this.entryKind.set(k));
    // A new branch starts on its first account again.
    effect(() => {
      this.session.branch();
      this.selectedId.set(null);
    });
  }

  protected select(a: BankAccount): void {
    this.selectedId.set(a.id);
    this.page.set(1);
  }

  protected setKind(k: BankEntryKind | ''): void {
    this.kind.set(k);
    this.page.set(1);
  }

  protected openEntry(): void {
    this.entryForm.reset({ kind: 'CardSettlement' });
    this.entryKind.set('CardSettlement');
    this.sheet.reset();
    this.editing.set({ kind: 'entry' });
  }

  protected openNew(): void {
    this.accountForm.reset({ openingBalance: 0, isActive: true });
    this.sheet.reset();
    this.editing.set({ kind: 'new' });
  }

  protected openEdit(account: BankAccount): void {
    this.accountForm.reset({
      bankName: account.bankName, accountName: account.accountName, accountNumber: account.accountNumber ?? '', isActive: account.isActive,
    });
    this.sheet.reset();
    this.editing.set({ kind: 'edit', account });
  }

  protected saveEntry(): void {
    const a = this.selected();
    if (!a || !readyToSubmit(this.entryForm)) return;
    const v = this.entryForm.getRawValue();
    this.sheet.run(this.api.record(a.id, {
      kind: v.kind, amount: Number(v.amount), occurredAt: v.occurredAt ? new Date(v.occurredAt).toISOString() : null,
      reference: nullIfEmpty(v.reference), note: nullIfEmpty(v.note),
    }), () => this.done('bank.entrySaved'));
  }

  protected saveAccount(): void {
    const b = this.session.branch();
    const e = this.editing();
    if (!b || !e || !readyToSubmit(this.accountForm)) return;
    const v = this.accountForm.getRawValue();
    if (e.kind === 'edit') {
      this.sheet.run(this.api.updateAccount(e.account.id, {
        bankName: v.bankName.trim(), accountName: v.accountName.trim(), accountNumber: nullIfEmpty(v.accountNumber), isActive: v.isActive,
      }), () => this.done('common.saved'));
    } else {
      this.sheet.run(this.api.createAccount({
        branchId: b.id, bankName: v.bankName.trim(), accountName: v.accountName.trim(), accountNumber: nullIfEmpty(v.accountNumber),
        openingBalance: Number(v.openingBalance) || 0, openingDate: v.openingDate ? new Date(v.openingDate).toISOString() : null,
      }), (acc) => {
        this.selectedId.set(acc.id);
        this.done('bank.accountAdded');
      });
    }
  }

  private done(key: 'bank.entrySaved' | 'bank.accountAdded' | 'common.saved'): void {
    this.editing.set(null);
    this.toast.show(this.i18n.t(key));
    this.accounts.reload();
    this.book.reload();
  }
}
