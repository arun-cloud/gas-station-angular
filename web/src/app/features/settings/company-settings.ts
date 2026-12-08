import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiService, toProblem } from '../../core/api/api.service';
import { Company, UpdateCompany } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { FieldError } from '../../shared/ui/field-error';
import { ServerErrors, nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadable } from '../../shared/ui/loadable';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';

@Component({
  selector: 'app-company-settings',
  imports: [ReactiveFormsModule, TranslatePipe, StateView, FieldError],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './settings-form.scss',
  template: `
    <h2>{{ 'settings.company' | t }}</h2>
    @if (!auth.isAdmin()) { <p class="note">{{ 'settings.adminOnly' | t }}</p> }
    <app-state-view [status]="company.status()" [error]="company.error()" (retry)="company.reload()">
      <form [formGroup]="form" (ngSubmit)="save()" novalidate class="panel">
        @if (formError()) { <p class="alert" role="alert">{{ formError() }}</p> }
        <div class="form-grid">
          <div class="field">
            <label for="c-name">{{ 'settings.companyName' | t }}</label>
            <input id="c-name" class="input" formControlName="name" dir="ltr" />
            <app-field-error [control]="form.controls.name" [server]="serverErrors()['name']" />
          </div>
          <div class="field">
            <label for="c-name-ar">{{ 'settings.companyNameAr' | t }}</label>
            <input id="c-name-ar" class="input" formControlName="nameAr" dir="rtl" lang="ar" />
          </div>
          <div class="field">
            <label for="c-vat">{{ 'settings.vatNumber' | t }}</label>
            <input id="c-vat" class="input num" formControlName="vatNumber" inputmode="numeric" dir="ltr" aria-describedby="c-vat-hint" />
            <span class="hint" id="c-vat-hint">{{ 'settings.vatNumberHint' | t }}</span>
            <app-field-error [control]="form.controls.vatNumber" [server]="serverErrors()['vatNumber']" />
          </div>
          <div class="field">
            <label for="c-cr">{{ 'settings.cr' | t }}</label>
            <input id="c-cr" class="input num" formControlName="commercialRegistration" dir="ltr" />
          </div>
          <div class="field">
            <label for="c-city">{{ 'branches.city' | t }}</label>
            <input id="c-city" class="input" formControlName="city" />
          </div>
          <div class="field">
            <label for="c-address">{{ 'branches.address' | t }}</label>
            <input id="c-address" class="input" formControlName="address" />
          </div>
          <div class="field">
            <label for="c-phone">{{ 'branches.phone' | t }}</label>
            <input id="c-phone" class="input" type="tel" formControlName="phone" dir="ltr" />
          </div>
          <div class="field">
            <label for="c-email">{{ 'settings.email' | t }}</label>
            <input id="c-email" class="input" type="email" formControlName="email" dir="ltr" />
            <app-field-error [control]="form.controls.email" [server]="serverErrors()['email']" />
          </div>
        </div>
        @if (auth.isAdmin()) {
          <div class="form-actions"><button type="submit" class="btn" [disabled]="busy()">{{ 'common.save' | t }}</button></div>
        }
      </form>
    </app-state-view>
  `,
})
export class CompanySettingsPage {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);
  private readonly i18n = inject(I18nService);
  protected readonly auth = inject(AuthService);
  protected readonly company = loadable(() => this.api.get<Company>('/api/company'));
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});

  protected readonly form = inject(FormBuilder).nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(200)]],
    nameAr: [''],
    vatNumber: ['', [Validators.required, Validators.pattern(/^3\d{13}3$/)]],
    commercialRegistration: [''],
    city: [''],
    address: [''],
    phone: [''],
    email: ['', Validators.email],
  });

  constructor() {
    effect(() => {
      const c = this.company.value();
      if (c) this.form.reset({
        name: c.name, nameAr: c.nameAr ?? '', vatNumber: c.vatNumber, commercialRegistration: c.commercialRegistration ?? '',
        city: c.city ?? '', address: c.address ?? '', phone: c.phone ?? '', email: c.email ?? '',
      });
      if (!this.auth.isAdmin()) this.form.disable();
    });
  }

  protected save(): void {
    if (!readyToSubmit(this.form)) return;
    const v = this.form.getRawValue();
    const body: UpdateCompany = {
      name: v.name.trim(), nameAr: nullIfEmpty(v.nameAr), vatNumber: v.vatNumber.trim(),
      commercialRegistration: nullIfEmpty(v.commercialRegistration), city: nullIfEmpty(v.city),
      address: nullIfEmpty(v.address), phone: nullIfEmpty(v.phone), email: nullIfEmpty(v.email),
    };
    this.busy.set(true);
    this.formError.set(null);
    this.api.put<Company>('/api/company', body).subscribe({
      next: (c) => {
        this.company.set(c);
        this.busy.set(false);
        this.toast.show(this.i18n.t('common.saved'));
      },
      error: (e: unknown) => {
        const p = toProblem(e);
        this.serverErrors.set(p.errors ?? {});
        this.formError.set(p.title);
        this.busy.set(false);
      },
    });
  }
}
