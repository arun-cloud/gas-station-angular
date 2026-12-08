import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { ApiService, toProblem } from '../../core/api/api.service';
import { Branch, PagedResult, UserListItem, UserRole, UserStatus } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { EnumLabelPipe, I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { FieldError } from '../../shared/ui/field-error';
import { ServerErrors, nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadable } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { PASSWORD_PATTERN } from '../auth/register';

type Mode = { kind: 'new' } | { kind: 'edit'; user: UserListItem } | { kind: 'approve'; user: UserListItem };

const ROLES: readonly UserRole[] = ['Cashier', 'Manager', 'Admin'];
const FILTERS: readonly (UserStatus | '')[] = ['', 'Pending', 'Active', 'Disabled'];

@Component({
  selector: 'app-users',
  imports: [ReactiveFormsModule, TranslatePipe, EnumLabelPipe, PageHeader, StateView, Sheet, FieldError],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './users.html',
  styleUrl: './users.scss',
})
export class Users {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly auth = inject(AuthService);
  protected readonly roles = ROLES;
  protected readonly filters = FILTERS;

  protected readonly status = signal<UserStatus | ''>(
    (inject(ActivatedRoute).snapshot.queryParamMap.get('status') as UserStatus | null) ?? '',
  );
  protected readonly search = signal('');
  protected readonly page = signal(1);

  protected readonly users = loadable(() =>
    this.api.get<PagedResult<UserListItem>>('/api/users', {
      status: this.status(), search: this.search(), page: this.page(), pageSize: 25,
    }),
  );
  protected readonly branches = loadable(() =>
    this.api.get<PagedResult<Branch>>('/api/branches', { isActive: true, pageSize: 200 }),
  );
  protected readonly isEmpty = computed(() => this.users.status() === 'ready' && !this.users.value()?.items.length);

  protected readonly mode = signal<Mode | null>(null);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});
  protected readonly selectedBranches = signal<ReadonlySet<string>>(new Set());

  protected readonly form = inject(FormBuilder).nonNullable.group({
    fullName: ['', [Validators.required, Validators.maxLength(120)]],
    email: ['', [Validators.required, Validators.email]],
    phoneNumber: [''],
    password: ['', [Validators.required, Validators.pattern(PASSWORD_PATTERN)]],
    role: ['Cashier' as UserRole, Validators.required],
  });

  protected readonly sheetTitle = computed(() => {
    const m = this.mode();
    if (!m) return '';
    if (m.kind === 'new') return this.i18n.t('users.newTitle');
    return this.i18n.t(m.kind === 'edit' ? 'users.editTitle' : 'users.approveTitle', { name: m.user.fullName });
  });

  protected applyFilter(status: UserStatus | ''): void {
    this.status.set(status);
    this.page.set(1);
    this.users.reload();
  }

  protected onSearch(value: string): void {
    this.search.set(value);
    this.page.set(1);
    this.users.reload();
  }

  protected goTo(page: number): void {
    this.page.set(page);
    this.users.reload();
  }

  protected openNew(): void {
    this.form.reset({ role: 'Cashier' });
    this.form.controls.email.enable();
    this.form.controls.password.enable();
    this.form.controls.fullName.enable();
    this.selectedBranches.set(new Set());
    this.open({ kind: 'new' });
  }

  protected openEdit(user: UserListItem, approve = false): void {
    this.form.reset({ fullName: user.fullName, email: user.email, phoneNumber: user.phoneNumber ?? '', role: user.role === 'Admin' || !approve ? user.role : 'Cashier' });
    this.form.controls.email.disable();
    this.form.controls.password.disable();
    if (approve) this.form.controls.fullName.disable(); else this.form.controls.fullName.enable();
    this.selectedBranches.set(new Set(user.branches.map((b) => b.id)));
    this.open(approve ? { kind: 'approve', user } : { kind: 'edit', user });
  }

  protected toggleBranch(id: string, checked: boolean): void {
    const next = new Set(this.selectedBranches());
    if (checked) next.add(id); else next.delete(id);
    this.selectedBranches.set(next);
  }

  protected setStatus(user: UserListItem, status: UserStatus): void {
    this.api.put<UserListItem>(`/api/users/${user.id}/status`, { status }).subscribe({
      next: () => {
        this.toast.show(this.i18n.t('common.saved'));
        this.users.reload();
      },
      error: (e: unknown) => this.toast.show(toProblem(e).title),
    });
  }

  protected save(): void {
    const m = this.mode();
    if (!m || !readyToSubmit(this.form)) return;
    const v = this.form.getRawValue();
    const branchIds = [...this.selectedBranches()];
    this.busy.set(true);
    this.formError.set(null);
    this.serverErrors.set({});

    const request =
      m.kind === 'new'
        ? this.api.post<UserListItem>('/api/users', { ...v, phoneNumber: nullIfEmpty(v.phoneNumber), branchIds })
        : m.kind === 'approve'
          ? this.api.post<UserListItem>(`/api/users/${m.user.id}/approve`, { role: v.role, branchIds })
          : this.api.put<UserListItem>(`/api/users/${m.user.id}`, {
              fullName: v.fullName, phoneNumber: nullIfEmpty(v.phoneNumber), role: v.role, branchIds,
            });

    request.subscribe({
      next: () => {
        this.busy.set(false);
        this.mode.set(null);
        this.toast.show(this.i18n.t(m.kind === 'new' ? 'users.created' : m.kind === 'approve' ? 'users.approved' : 'common.saved'));
        this.users.reload();
      },
      error: (e: unknown) => {
        const p = toProblem(e);
        this.serverErrors.set(p.errors ?? {});
        this.formError.set(p.title);
        this.busy.set(false);
      },
    });
  }

  protected statusClass(s: UserStatus): string {
    return s === 'Active' ? 'status status--go' : s === 'Pending' ? 'status status--wait' : 'status status--halt';
  }

  private open(mode: Mode): void {
    this.formError.set(null);
    this.serverErrors.set({});
    this.mode.set(mode);
  }
}
