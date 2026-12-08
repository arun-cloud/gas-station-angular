import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiService, toProblem } from '../../core/api/api.service';
import { CompanySettings, UpdateCompanySettings } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { ServerErrors, readyToSubmit } from '../../shared/ui/form-utils';
import { loadable } from '../../shared/ui/loadable';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';

const DATE_FORMATS = ['dd/MM/yyyy', 'yyyy-MM-dd', 'MM/dd/yyyy'] as const;

@Component({
  selector: 'app-general-settings',
  imports: [ReactiveFormsModule, TranslatePipe, StateView, FieldError],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './settings-form.scss',
  template: `
    <h2>{{ 'settings.general' | t }}</h2>
    @if (!auth.isAdmin()) { <p class="note">{{ 'settings.adminOnly' | t }}</p> }
    <app-state-view [status]="settings.status()" [error]="settings.error()" (retry)="settings.reload()">
      <form [formGroup]="form" (ngSubmit)="save()" novalidate class="panel">
        @if (formError()) { <p class="alert" role="alert">{{ formError() }}</p> }
        <div class="form-grid">
          <div class="field">
            <label for="s-vat">{{ 'settings.vatRate' | t }}</label>
            <input id="s-vat" class="input num" type="number" step="0.01" min="0" max="100" formControlName="vatRate" dir="ltr" />
            <app-field-error [control]="form.controls.vatRate" [server]="serverErrors()['vatRate']" />
          </div>
          <div class="field">
            <label for="s-cur">{{ 'settings.currency' | t }}</label>
            <input id="s-cur" class="input num" formControlName="currency" maxlength="3" dir="ltr" />
            <app-field-error [control]="form.controls.currency" [server]="serverErrors()['currency']" />
          </div>
          <label class="check wide">
            <input type="checkbox" formControlName="pricesIncludeVat" /> {{ 'settings.pricesIncludeVat' | t }}
          </label>
          <div class="field">
            <label for="s-lang">{{ 'settings.language' | t }}</label>
            <select id="s-lang" class="input" formControlName="defaultLanguage">
              <option value="ar">العربية</option>
              <option value="en">English</option>
            </select>
          </div>
          <div class="field">
            <label for="s-tz">{{ 'settings.timeZone' | t }}</label>
            <input id="s-tz" class="input" formControlName="timeZone" dir="ltr" />
            <app-field-error [control]="form.controls.timeZone" [server]="serverErrors()['timeZone']" />
          </div>
          <div class="field">
            <label for="s-cut">{{ 'settings.cutoff' | t }}</label>
            <input id="s-cut" class="input num" type="time" formControlName="businessDayCutoff" dir="ltr" aria-describedby="s-cut-hint" />
            <span class="hint" id="s-cut-hint">{{ 'settings.cutoffHint' | t }}</span>
            <app-field-error [control]="form.controls.businessDayCutoff" [server]="serverErrors()['businessDayCutoff']" />
          </div>
          <div class="field">
            <label for="s-df">{{ 'settings.dateFormat' | t }}</label>
            <select id="s-df" class="input" formControlName="dateFormat" dir="ltr">
              @for (f of dateFormats; track f) { <option [value]="f">{{ f }}</option> }
            </select>
          </div>
          <div class="field">
            <label for="s-md">{{ 'settings.moneyDecimals' | t }}</label>
            <input id="s-md" class="input num" type="number" min="0" max="4" formControlName="moneyDecimals" dir="ltr" />
            <app-field-error [control]="form.controls.moneyDecimals" />
          </div>
          <div class="field">
            <label for="s-tol">{{ 'settings.calTolerance' | t }}</label>
            <input id="s-tol" class="input num" type="number" step="0.01" min="0.01" max="5" formControlName="calibrationTolerancePercent" dir="ltr" />
            <app-field-error [control]="form.controls.calibrationTolerancePercent" [server]="serverErrors()['calibrationTolerancePercent']" />
          </div>
          <div class="field">
            <label for="s-int">{{ 'settings.calInterval' | t }}</label>
            <input id="s-int" class="input num" type="number" min="1" max="1095" formControlName="calibrationIntervalDays" dir="ltr" />
            <app-field-error [control]="form.controls.calibrationIntervalDays" [server]="serverErrors()['calibrationIntervalDays']" />
          </div>
          <div class="field">
            <label for="s-cvt">{{ 'settings.cashTolerance' | t }} ({{ form.controls.currency.value }})</label>
            <input id="s-cvt" class="input num" type="number" step="0.01" min="0" formControlName="cashVarianceTolerance" dir="ltr" aria-describedby="s-cvt-h" />
            <span id="s-cvt-h" class="hint">{{ 'settings.cashToleranceHint' | t }}</span>
            <app-field-error [control]="form.controls.cashVarianceTolerance" [server]="serverErrors()['cashVarianceTolerance']" />
          </div>
          <div class="field">
            <label for="s-wst">{{ 'settings.wetTolerance' | t }}</label>
            <input id="s-wst" class="input num" type="number" step="0.01" min="0" max="10" formControlName="wetStockTolerancePercent" dir="ltr" aria-describedby="s-wst-h" />
            <span id="s-wst-h" class="hint">{{ 'settings.wetToleranceHint' | t }}</span>
            <app-field-error [control]="form.controls.wetStockTolerancePercent" [server]="serverErrors()['wetStockTolerancePercent']" />
          </div>
          <label class="check"><input type="checkbox" formControlName="requireOpenShiftForSales" /> {{ 'settings.requireShift' | t }}</label>
          <div class="field">
            <label for="s-vd">{{ 'settings.volumeDecimals' | t }}</label>
            <input id="s-vd" class="input num" type="number" min="0" max="4" formControlName="volumeDecimals" dir="ltr" />
            <app-field-error [control]="form.controls.volumeDecimals" />
          </div>
        </div>
        @if (auth.isAdmin()) {
          <div class="form-actions"><button type="submit" class="btn" [disabled]="busy()">{{ 'common.save' | t }}</button></div>
        }
      </form>
    </app-state-view>
  `,
})
export class GeneralSettingsPage {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);
  private readonly i18n = inject(I18nService);
  private readonly session = inject(SessionStore);
  protected readonly auth = inject(AuthService);
  protected readonly dateFormats = DATE_FORMATS;
  protected readonly settings = loadable(() => this.api.get<CompanySettings>('/api/company/settings'));
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});

  protected readonly form = inject(FormBuilder).nonNullable.group({
    vatRate: [15, [Validators.required, Validators.min(0), Validators.max(100)]],
    pricesIncludeVat: [true],
    currency: ['SAR', [Validators.required, Validators.pattern(/^[A-Z]{3}$/)]],
    defaultLanguage: ['ar' as 'ar' | 'en', Validators.required],
    timeZone: ['Asia/Riyadh', Validators.required],
    businessDayCutoff: ['00:00', [Validators.required, Validators.pattern(/^\d{2}:\d{2}$/)]],
    dateFormat: ['dd/MM/yyyy', Validators.required],
    moneyDecimals: [2, [Validators.required, Validators.min(0), Validators.max(4)]],
    volumeDecimals: [3, [Validators.required, Validators.min(0), Validators.max(4)]],
    calibrationTolerancePercent: [0.5, [Validators.required, Validators.min(0.01), Validators.max(5)]],
    calibrationIntervalDays: [180, [Validators.required, Validators.min(1), Validators.max(1095)]],
    requireOpenShiftForSales: [true],
    cashVarianceTolerance: [5, [Validators.required, Validators.min(0), Validators.max(10000)]],
    wetStockTolerancePercent: [0.5, [Validators.required, Validators.min(0), Validators.max(10)]],
  });

  constructor() {
    effect(() => {
      const s = this.settings.value();
      if (s) this.form.reset({ ...s });
      if (!this.auth.isAdmin()) this.form.disable();
    });
  }

  protected save(): void {
    if (!readyToSubmit(this.form)) return;
    const body: UpdateCompanySettings = { ...this.form.getRawValue() };
    this.busy.set(true);
    this.formError.set(null);
    this.api.put<CompanySettings>('/api/company/settings', body).subscribe({
      next: (s) => {
        this.settings.set(s);
        this.session.settings.set(s);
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
