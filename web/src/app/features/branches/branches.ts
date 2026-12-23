import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiService, toProblem } from '../../core/api/api.service';
import { Branch, PagedResult, SalesEntryMode, SaveBranch } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { FieldError } from '../../shared/ui/field-error';
import { ServerErrors, nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadable } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';

@Component({
  selector: 'app-branches',
  imports: [ReactiveFormsModule, TranslatePipe, PageHeader, StateView, Sheet, FieldError],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './branches.html',
  styles: `
    .stack { display: grid; gap: var(--s-4); }
    .code { font-weight: 600; color: var(--canopy); font-size: var(--step-1); }
    .alert { padding: var(--s-3) var(--s-4); border-radius: var(--radius-control); background: var(--halt-soft); color: var(--halt); }
    .actions { white-space: nowrap; }
    .actions .btn + .btn { margin-inline-start: var(--s-2); }
    .nat-address { border: 1px solid var(--concrete); border-radius: var(--radius-control); padding: var(--s-3) var(--s-4); display: grid; gap: var(--s-3); margin: 0; }
    .nat-address legend { font-weight: 600; padding-inline: var(--s-1); }
  `,
})
export class Branches {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);
  private readonly auth = inject(AuthService);
  protected readonly i18n = inject(I18nService);

  protected readonly branches = loadable(() => this.api.get<PagedResult<Branch>>('/api/branches', { pageSize: 200 }));
  protected readonly isEmpty = computed(() => this.branches.status() === 'ready' && !this.branches.value()?.items.length);

  protected readonly editing = signal<Branch | 'new' | null>(null);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});

  protected readonly form = inject(FormBuilder).nonNullable.group({
    code: ['', [Validators.required, Validators.maxLength(20), Validators.pattern(/^[A-Za-z0-9-]+$/)]],
    name: ['', [Validators.required, Validators.maxLength(150)]],
    nameAr: ['', Validators.maxLength(150)],
    city: ['', Validators.maxLength(100)],
    address: ['', Validators.maxLength(300)],
    phone: ['', Validators.maxLength(20)],
    buildingNumber: ['', Validators.pattern(/^[0-9]{4}$/)],
    district: ['', Validators.maxLength(100)],
    postalCode: ['', Validators.pattern(/^[0-9]{5}$/)],
    salesEntry: ['EverySale' as SalesEntryMode],
  });

  protected readonly sheetTitle = computed(() => {
    const e = this.editing();
    if (e === null) return '';
    return e === 'new' ? this.i18n.t('branches.newTitle') : this.i18n.t('branches.editTitle', { name: e.name });
  });

  protected openNew(): void {
    this.form.reset();
    this.open('new');
  }

  protected openEdit(b: Branch): void {
    this.form.reset({ code: b.code, name: b.name, nameAr: b.nameAr ?? '', city: b.city ?? '', address: b.address ?? '', phone: b.phone ?? '',
      buildingNumber: b.buildingNumber ?? '', district: b.district ?? '', postalCode: b.postalCode ?? '', salesEntry: b.salesEntry });
    this.open(b);
  }

  protected save(): void {
    const e = this.editing();
    if (e === null || !readyToSubmit(this.form)) return;
    const v = this.form.getRawValue();
    const body: SaveBranch = {
      code: v.code.trim(), name: v.name.trim(), nameAr: nullIfEmpty(v.nameAr), city: nullIfEmpty(v.city),
      address: nullIfEmpty(v.address), phone: nullIfEmpty(v.phone),
      buildingNumber: nullIfEmpty(v.buildingNumber), district: nullIfEmpty(v.district), postalCode: nullIfEmpty(v.postalCode), salesEntry: v.salesEntry,
    };
    this.busy.set(true);
    const req = e === 'new' ? this.api.post<Branch>('/api/branches', body) : this.api.put<Branch>(`/api/branches/${e.id}`, body);
    req.subscribe({
      next: () => {
        this.busy.set(false);
        this.editing.set(null);
        this.toast.show(this.i18n.t(e === 'new' ? 'branches.created' : 'common.saved'));
        this.branches.reload();
        this.auth.reloadUser().subscribe(); // keep the branch switcher in sync
      },
      error: (err: unknown) => {
        const p = toProblem(err);
        this.serverErrors.set(p.errors ?? {});
        this.formError.set(p.title);
        this.busy.set(false);
      },
    });
  }

  protected setActive(b: Branch, isActive: boolean): void {
    this.api.put<Branch>(`/api/branches/${b.id}/active`, { isActive }).subscribe({
      next: () => {
        this.toast.show(this.i18n.t('common.saved'));
        this.branches.reload();
        this.auth.reloadUser().subscribe();
      },
      error: (err: unknown) => this.toast.show(toProblem(err).title),
    });
  }

  private open(target: Branch | 'new'): void {
    this.formError.set(null);
    this.serverErrors.set({});
    this.editing.set(target);
  }
}
