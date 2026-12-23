import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { AbstractControl, FormArray, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { toProblem } from '../../core/api/api.service';
import { TankStart } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { FORMAT_PIPES } from '../../core/format/format';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { BranchRequired } from '../../core/state/branch-required';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { ServerErrors, readyToSubmit } from '../../shared/ui/form-utils';
import { loadableFor } from '../../shared/ui/loadable';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { AutomationApi } from './automation-api';
import { parseRecipients, recipientsValid } from './recipients';

function coverMoreThanReorder(g: AbstractControl): ValidationErrors | null {
  const v = g.value as { reorderDays: number; coverDays: number };
  return Number(v.coverDays) > Number(v.reorderDays) ? null : { cover: true };
}
/** Switched on needs an address; whatever is typed must look like addresses. */
function recipientsOk(g: AbstractControl): ValidationErrors | null {
  const v = g.value as { emailEnabled: boolean; recipients: string };
  const list = parseRecipients(v.recipients ?? '');
  return recipientsValid(list) && (!v.emailEnabled || list.length > 0) ? null : { recipients: true };
}

/** Per branch: when and to whom the morning report goes, and the rules behind the fuel order advice. */
@Component({
  selector: 'app-automation-settings',
  imports: [ReactiveFormsModule, TranslatePipe, StateView, FieldError, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './automation-settings.html',
  styleUrls: ['../settings/settings-form.scss', './automation-settings.scss'],
})
export class AutomationSettingsPage {
  private readonly api = inject(AutomationApi);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly auth = inject(AuthService);
  protected readonly session = inject(SessionStore);

  protected readonly settings = loadableFor(() => this.session.branch()?.id ?? null, (id) => this.api.settings(id));
  protected readonly currency = computed(() => this.session.settings()?.currency ?? '');
  protected readonly busy = signal(false);
  protected readonly testing = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});

  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly form = this.fb.group({
    emailEnabled: [false],
    sendAt: ['07:00', [Validators.required, Validators.pattern(/^\d{2}:\d{2}$/)]],
    recipients: [''],
    language: ['ar' as 'ar' | 'en'],
    monthTarget: [null as number | null, Validators.min(1)],
    reorderDays: [2, [Validators.required, Validators.min(0.5), Validators.max(30)]],
    coverDays: [4, [Validators.required, Validators.min(1), Validators.max(60)]],
    maxLoadLitres: [20000, [Validators.required, Validators.min(100), Validators.max(200000)]],
    roundToLitres: [1000, [Validators.required, Validators.min(1), Validators.max(50000)]],
    tanks: this.fb.array([] as ReturnType<AutomationSettingsPage['tank']>[]),
  }, { validators: [coverMoreThanReorder, recipientsOk] });

  constructor() {
    effect(() => {
      const s = this.settings.value();
      if (!s) return;
      this.tanks.clear();
      for (const t of s.tanks) this.tanks.push(this.tank(t));
      this.form.reset({ ...s, recipients: s.recipients.join('\n'), tanks: this.tanks.getRawValue() });
      if (!this.auth.isAdmin()) this.form.disable();
    });
  }

  private tank(t: TankStart) {
    return this.fb.group({ tankId: [t.tankId], startingDailyLitres: [t.startingDailyLitres, Validators.min(0)] });
  }
  protected get tanks(): FormArray<ReturnType<AutomationSettingsPage['tank']>> { return this.form.controls.tanks; }
  protected fuelName(t: TankStart): string { return this.i18n.localName({ name: t.fuelName, nameAr: t.fuelNameAr }); }

  protected save(): void {
    const b = this.session.branch();
    if (!b || !readyToSubmit(this.form)) return;
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.formError.set(null);
    this.serverErrors.set({});
    this.api.save({
      ...v, branchId: b.id, recipients: parseRecipients(v.recipients), monthTarget: v.monthTarget || null,
      tanks: v.tanks.map((t) => ({ tankId: t.tankId, startingDailyLitres: t.startingDailyLitres || null })),
    }).subscribe({
      next: (s) => {
        this.busy.set(false);
        this.settings.set(s);
        this.toast.show(this.i18n.t('common.saved'));
      },
      error: (e: unknown) => {
        const p = toProblem(e);
        this.busy.set(false);
        this.serverErrors.set(p.errors ?? {});
        this.formError.set(p.title);
      },
    });
  }

  protected sendTest(): void {
    const b = this.session.branch();
    if (!b) return;
    this.testing.set(true);
    this.formError.set(null);
    this.api.sendTest(b.id).subscribe({
      next: () => { this.testing.set(false); this.toast.show(this.i18n.t('auto.testSent')); },
      error: (e: unknown) => { this.testing.set(false); this.formError.set(toProblem(e).title); },
    });
  }
}
