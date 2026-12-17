import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { BranchRef, BranchTransfer, BranchTransferStatus } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { FORMAT_PIPES } from '../../core/format/format';
import { TranslationKey } from '../../core/i18n/en';
import { EnumLabelPipe, I18nService, TranslatePipe, countForm } from '../../core/i18n/i18n.service';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadable, loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { SheetState } from '../purchasing/sheet-state';
import { TreasuryApi } from './treasury-api';

type View = 'Pending' | 'Approved' | 'all';
type Editing = { kind: 'new' } | { kind: 'reject'; transfer: BranchTransfer } | null;

/** Where the money is: cash and bank per branch, what the branches owe one another, and the transfers behind it. */
@Component({
  selector: 'app-money',
  imports: [ReactiveFormsModule, TranslatePipe, EnumLabelPipe, PageHeader, StateView, Sheet, FieldError, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './money.html',
  styleUrls: ['../purchasing/purchasing.scss', './treasury.scss'],
})
export class MoneyPage {
  private readonly api = inject(TreasuryApi);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly auth = inject(AuthService);

  protected readonly position = loadable(() => this.api.position());
  protected readonly views: readonly View[] = ['Pending', 'Approved', 'all'];
  protected readonly view = signal<View>('all');
  protected readonly page = signal(1);
  protected readonly transfers = loadableFor(
    () => ({ v: this.view(), p: this.page() }),
    (q) => this.api.transfers({ status: q.v === 'all' ? '' : (q.v as BranchTransferStatus), page: q.p }),
  );
  protected readonly emptyTransfers = computed(() => this.transfers.status() === 'ready' && !this.transfers.value()?.items.length);
  protected readonly destinations = loadableFor(() => (this.editing()?.kind === 'new' ? 'go' : null), () => this.api.destinations());

  protected readonly editing = signal<Editing>(null);
  protected readonly rejecting = computed(() => {
    const e = this.editing();
    return e?.kind === 'reject' ? e.transfer : null;
  });
  protected readonly sheet = new SheetState();
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly form = this.fb.group({
    fromBranchId: ['', Validators.required],
    fromBankAccountId: [''],
    toBranchId: ['', Validators.required],
    toBankAccountId: [''],
    amount: [null as number | null, [Validators.required, Validators.min(0.01)]],
    occurredAt: [''],
    reference: ['', Validators.maxLength(50)],
    note: ['', Validators.maxLength(300)],
  });
  protected readonly rejectForm = this.fb.group({ reason: ['', [Validators.required, Validators.maxLength(300)]] });
  private readonly fromId = signal('');
  private readonly toId = signal('');
  protected readonly fromAccounts = computed(() => this.destinations.value()?.find((d) => d.branch.id === this.fromId())?.bankAccounts ?? []);
  protected readonly toChoices = computed(() => (this.destinations.value() ?? []).filter((d) => d.branch.id !== this.fromId()));
  protected readonly toAccounts = computed(() => this.destinations.value()?.find((d) => d.branch.id === this.toId())?.bankAccounts ?? []);

  constructor() {
    this.form.controls.fromBranchId.valueChanges.subscribe((id) => {
      this.fromId.set(id);
      this.form.controls.fromBankAccountId.setValue('');
    });
    this.form.controls.toBranchId.valueChanges.subscribe((id) => {
      this.toId.set(id);
      this.form.controls.toBankAccountId.setValue('');
    });
  }

  protected name(b: BranchRef): string {
    return this.i18n.localName(b);
  }

  protected pendingText(n: number): string {
    return this.i18n.t(`money.pendingBanner.${countForm(n)}`, { n });
  }

  protected viewKey(v: View): TranslationKey {
    return v === 'all' ? 'ap.view.all' : `transferStatus.${v}`;
  }

  protected setView(v: View): void {
    this.view.set(v);
    this.page.set(1);
  }

  protected statusClass(t: BranchTransfer): string {
    switch (t.status) {
      case 'Approved': return 'status status--go';
      case 'Pending': return 'status status--wait';
      case 'Rejected': return 'status status--halt';
      default: return 'status';
    }
  }

  protected openNew(): void {
    const from = this.session.branch()?.id ?? '';
    this.form.reset({ fromBranchId: from });
    this.fromId.set(from);
    this.toId.set('');
    this.sheet.reset();
    this.editing.set({ kind: 'new' });
  }

  protected save(): void {
    if (!readyToSubmit(this.form)) return;
    const v = this.form.getRawValue();
    this.sheet.run(this.api.createTransfer({
      fromBranchId: v.fromBranchId, toBranchId: v.toBranchId, amount: Number(v.amount), fromBankAccountId: v.fromBankAccountId || null,
      toBankAccountId: v.toBankAccountId || null, occurredAt: v.occurredAt ? new Date(v.occurredAt).toISOString() : null,
      reference: nullIfEmpty(v.reference), note: nullIfEmpty(v.note),
    }), (t) => this.done(t.status === 'Approved' ? 'money.booked' : 'money.sentForApproval'));
  }

  protected approve(t: BranchTransfer): void {
    this.sheet.run(this.api.approve(t.id), () => this.done('money.approved'));
  }

  protected openReject(t: BranchTransfer): void {
    this.rejectForm.reset();
    this.sheet.reset();
    this.editing.set({ kind: 'reject', transfer: t });
  }

  protected reject(t: BranchTransfer): void {
    if (!readyToSubmit(this.rejectForm)) return;
    this.sheet.run(this.api.reject(t.id, this.rejectForm.getRawValue().reason.trim()), () => this.done('money.rejected'));
  }

  protected cancel(t: BranchTransfer): void {
    this.sheet.run(this.api.cancel(t.id), () => this.done('money.withdrawn'));
  }

  private done(key: 'money.booked' | 'money.sentForApproval' | 'money.approved' | 'money.rejected' | 'money.withdrawn'): void {
    this.editing.set(null);
    this.toast.show(this.i18n.t(key));
    this.position.reload();
    this.transfers.reload();
  }
}
