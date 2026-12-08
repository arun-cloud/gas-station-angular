import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiService, toProblem } from '../../core/api/api.service';
import { FuelProduct } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { FieldError } from '../../shared/ui/field-error';
import { ServerErrors, nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadable } from '../../shared/ui/loadable';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';

@Component({
  selector: 'app-fuels',
  imports: [ReactiveFormsModule, TranslatePipe, StateView, Sheet, FieldError],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './settings-form.scss',
  template: `
    <div class="top">
      <h2>{{ 'settings.fuels' | t }}</h2>
      @if (auth.isAdmin()) { <button type="button" class="btn btn--quiet" (click)="edit(null)">{{ 'fuels.add' | t }}</button> }
    </div>
    <app-state-view [status]="fuels.status()" [error]="fuels.error()" (retry)="fuels.reload()">
      <div class="table-wrap">
        <table class="data">
          <thead>
            <tr>
              <th scope="col">{{ 'fuels.color' | t }}</th>
              <th scope="col">{{ 'reference.code' | t }}</th>
              <th scope="col">{{ 'reference.name' | t }}</th>
              <th scope="col">{{ 'reference.nameAr' | t }}</th>
              <th scope="col">{{ 'users.status' | t }}</th>
              <th scope="col" class="end"><span class="visually-hidden">{{ 'common.edit' | t }}</span></th>
            </tr>
          </thead>
          <tbody>
            @for (f of fuels.value(); track f.id) {
              <tr>
                <td><span class="handle" [style.background]="f.colorHex" aria-hidden="true"></span> <span class="num">{{ f.colorHex }}</span></td>
                <td class="num">{{ f.code }}</td>
                <td>{{ f.name }}</td>
                <td lang="ar" dir="rtl">{{ f.nameAr ?? '—' }}</td>
                <td><span [class]="f.isActive ? 'status status--go' : 'status'">{{ (f.isActive ? 'common.active' : 'common.inactive') | t }}</span></td>
                <td class="end">
                  @if (auth.isAdmin()) {
                    <button type="button" class="btn btn--quiet btn--small" (click)="edit(f)">{{ 'common.edit' | t }}</button>
                    <button type="button" class="btn btn--quiet btn--small" (click)="toggle(f)">{{ (f.isActive ? 'common.deactivate' : 'common.activate') | t }}</button>
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    </app-state-view>

    <app-sheet [heading]="title()" [open]="editing() !== null" (closed)="editing.set(null)">
      <form [formGroup]="form" (ngSubmit)="save()" novalidate class="stack">
        @if (formError()) { <p class="alert" role="alert">{{ formError() }}</p> }
        <div class="field">
          <label for="f-code">{{ 'reference.code' | t }}</label>
          <input id="f-code" class="input num" formControlName="code" dir="ltr" />
          <app-field-error [control]="form.controls.code" [server]="serverErrors()['code']" />
        </div>
        <div class="field">
          <label for="f-name">{{ 'reference.name' | t }}</label>
          <input id="f-name" class="input" formControlName="name" dir="ltr" />
          <app-field-error [control]="form.controls.name" [server]="serverErrors()['name']" />
        </div>
        <div class="field">
          <label for="f-name-ar">{{ 'reference.nameAr' | t }}</label>
          <input id="f-name-ar" class="input" formControlName="nameAr" dir="rtl" lang="ar" />
        </div>
        <div class="field">
          <label for="f-color">{{ 'fuels.color' | t }}</label>
          <input id="f-color" class="input color" type="color" formControlName="colorHex" />
        </div>
        <div class="field">
          <label for="f-sort">{{ 'reference.sortOrder' | t }}</label>
          <input id="f-sort" class="input num" type="number" min="0" formControlName="sortOrder" dir="ltr" />
        </div>
        <div class="form-actions">
          <button type="submit" class="btn" [disabled]="busy()">{{ 'common.save' | t }}</button>
          <button type="button" class="btn btn--quiet" (click)="editing.set(null)">{{ 'common.cancel' | t }}</button>
        </div>
      </form>
    </app-sheet>
  `,
  styles: `
    .top { display: flex; justify-content: space-between; align-items: center; margin-block-end: var(--s-4); }
    .top h2 { margin: 0; }
    .handle { display: inline-block; width: 0.6rem; height: 1.6rem; border-radius: 2px; vertical-align: middle; }
    .stack { display: grid; gap: var(--s-4); }
    .color { padding: 2px; width: 5rem; }
    td.end .btn + .btn { margin-inline-start: var(--s-2); }
  `,
})
export class FuelsPage {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);
  private readonly i18n = inject(I18nService);
  protected readonly auth = inject(AuthService);
  protected readonly fuels = loadable(() => this.api.get<FuelProduct[]>('/api/fuel-products', { includeInactive: true }));
  protected readonly editing = signal<FuelProduct | 'new' | null>(null);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});
  protected readonly title = computed(() => {
    const e = this.editing();
    return e === null ? '' : e === 'new' ? this.i18n.t('fuels.newTitle') : this.i18n.t('branches.editTitle', { name: e.name });
  });

  protected readonly form = inject(FormBuilder).nonNullable.group({
    code: ['', [Validators.required, Validators.maxLength(30), Validators.pattern(/^[A-Za-z0-9_]+$/)]],
    name: ['', [Validators.required, Validators.maxLength(100)]],
    nameAr: [''],
    colorHex: ['#2E7D32', Validators.required],
    sortOrder: [10, Validators.min(0)],
  });

  protected edit(f: FuelProduct | null): void {
    const next = (this.fuels.value() ?? []).reduce((m, x) => Math.max(m, x.sortOrder), 0) + 10;
    this.form.reset(f ? { code: f.code, name: f.name, nameAr: f.nameAr ?? '', colorHex: f.colorHex, sortOrder: f.sortOrder } : { sortOrder: next });
    this.formError.set(null);
    this.serverErrors.set({});
    this.editing.set(f ?? 'new');
  }

  protected save(): void {
    const e = this.editing();
    if (e === null || !readyToSubmit(this.form)) return;
    const v = this.form.getRawValue();
    const body = { ...v, nameAr: nullIfEmpty(v.nameAr), colorHex: v.colorHex.toUpperCase() };
    this.busy.set(true);
    const req = e === 'new' ? this.api.post<FuelProduct>('/api/fuel-products', body) : this.api.put<FuelProduct>(`/api/fuel-products/${e.id}`, body);
    req.subscribe({
      next: () => {
        this.busy.set(false);
        this.editing.set(null);
        this.toast.show(this.i18n.t('common.saved'));
        this.fuels.reload();
      },
      error: (err: unknown) => {
        const p = toProblem(err);
        this.serverErrors.set(p.errors ?? {});
        this.formError.set(p.title);
        this.busy.set(false);
      },
    });
  }

  protected toggle(f: FuelProduct): void {
    this.api.put(`/api/fuel-products/${f.id}/active`, { isActive: !f.isActive }).subscribe({
      next: () => this.fuels.reload(),
      error: (err: unknown) => this.toast.show(toProblem(err).title),
    });
  }
}
