import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { ApiService, toProblem } from '../../core/api/api.service';
import { CashMovement, CashMovementKind, Safe } from '../../core/api/models';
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
import { TreasuryApi } from '../treasury/treasury-api';

const KINDS: readonly CashMovementKind[] = [
  'FloatIssued', 'Drop', 'ShiftHandover', 'BankDeposit', 'BankWithdrawal', 'SupplierPayment', 'Expense', 'TransferIn', 'TransferOut', 'Adjustment',
];

/** Cash office: the branch safe balance, its ledger, bank deposits into the bank book, and corrections. */
@Component({
  selector: 'app-cash',
  imports: [ReactiveFormsModule, RouterLink, TranslatePipe, EnumLabelPipe, PageHeader, StateView, Sheet, FieldError, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './cash.html',
  styleUrl: './cash.scss',
})
export class CashOffice {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly kinds = KINDS;

  protected readonly kind = signal<CashMovementKind | ''>('');
  protected readonly page = signal(1);
  protected readonly safe = loadableFor(
    () => (this.session.branch() ? { b: this.session.branch()!.id, k: this.kind(), p: this.page() } : null),
    (q) => this.api.get<Safe>('/api/cash/safe', { branchId: q.b, kind: q.k, page: q.p, pageSize: 25 }),
  );
  private readonly treasury = inject(TreasuryApi);
  /** Bank accounts a deposit can go into, loaded when the deposit sheet opens. */
  protected readonly accounts = loadableFor(
    () => (this.sheet() === 'deposit' ? this.session.branch()?.id ?? null : null),
    (b) => this.treasury.accounts(b),
  );
  protected readonly activeAccounts = computed(() => (this.accounts.value() ?? []).filter((a) => a.isActive));
  protected readonly empty = computed(() => this.safe.status() === 'ready' && !this.safe.value()?.movements.items.length);

  protected readonly sheet = signal<'deposit' | 'adjust' | null>(null);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});

  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly depositForm = this.fb.group({
    amount: [0, [Validators.required, Validators.min(0.01)]],
    bankAccountId: ['', Validators.required],
    reference: ['', [Validators.required, Validators.maxLength(50)]],
    depositedAt: [''],
    note: ['', Validators.maxLength(300)],
  });
  protected readonly adjustForm = this.fb.group({
    direction: ['in' as 'in' | 'out'],
    amount: [0, [Validators.required, Validators.min(0.01)]],
    note: ['', [Validators.required, Validators.maxLength(300)]],
  });

  protected setKind(k: CashMovementKind | ''): void {
    this.kind.set(k);
    this.page.set(1);
  }

  protected openSheet(kind: 'deposit' | 'adjust'): void {
    this.formError.set(null);
    this.serverErrors.set({});
    this.depositForm.reset();
    this.adjustForm.reset();
    this.sheet.set(kind);
  }

  protected deposit(): void {
    const b = this.session.branch();
    if (!b || !readyToSubmit(this.depositForm)) return;
    const v = this.depositForm.getRawValue();
    this.submit(this.api.post<CashMovement>('/api/cash/deposits', {
      branchId: b.id, bankAccountId: v.bankAccountId, amount: v.amount, reference: v.reference.trim(),
      depositedAt: v.depositedAt ? new Date(v.depositedAt).toISOString() : null, note: nullIfEmpty(v.note),
    }), 'cash.depositSaved');
  }

  protected adjust(): void {
    const b = this.session.branch();
    if (!b || !readyToSubmit(this.adjustForm)) return;
    const v = this.adjustForm.getRawValue();
    this.submit(this.api.post<CashMovement>('/api/cash/adjustments', {
      branchId: b.id, amount: v.direction === 'out' ? -v.amount : v.amount, note: v.note.trim(),
    }), 'cash.adjustSaved');
  }

  private submit(req: Observable<CashMovement>, done: 'cash.depositSaved' | 'cash.adjustSaved'): void {
    this.busy.set(true);
    this.formError.set(null);
    req.subscribe({
      next: () => {
        this.busy.set(false);
        this.sheet.set(null);
        this.toast.show(this.i18n.t(done));
        this.safe.reload();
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
