import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { toProblem } from '../../core/api/api.service';
import { AuthService } from '../../core/auth/auth.service';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { FieldError } from '../../shared/ui/field-error';
import { ServerErrors, nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';

export const PASSWORD_PATTERN = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{8,128}$/;

@Component({
  selector: 'app-register',
  imports: [ReactiveFormsModule, RouterLink, TranslatePipe, FieldError],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './auth-frame.scss',
  template: `
    <header class="canopy">
      <div>
        <div class="brand">{{ 'app.name' | t }}</div>
        <div class="tag">{{ 'app.tagline' | t }}</div>
      </div>
      <button type="button" class="btn btn--small lang" (click)="i18n.toggle()">{{ 'nav.language' | t }}</button>
    </header>
    <main class="body">
      @if (done()) {
        <form>
          <h1>{{ 'auth.registerTitle' | t }}</h1>
          <p class="ok" role="status">{{ 'auth.requestSent' | t }}</p>
          <a class="btn" routerLink="/login">{{ 'auth.signIn' | t }}</a>
        </form>
      } @else {
        <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <h1>{{ 'auth.registerTitle' | t }}</h1>
          <p class="hint">{{ 'auth.registerHint' | t }}</p>
          @if (error()) { <p class="alert" role="alert">{{ error() }}</p> }

          <div class="field">
            <label for="fullName">{{ 'auth.fullName' | t }}</label>
            <input id="fullName" class="input" formControlName="fullName" autocomplete="name" aria-describedby="fn-err" />
            <app-field-error [control]="form.controls.fullName" [server]="serverErrors()['fullName']" id="fn-err" />
          </div>
          <div class="field">
            <label for="email">{{ 'auth.email' | t }}</label>
            <input id="email" class="input" type="email" formControlName="email" autocomplete="email" dir="ltr" aria-describedby="em-err" />
            <app-field-error [control]="form.controls.email" [server]="serverErrors()['email']" id="em-err" />
          </div>
          <div class="field">
            <label for="phone">{{ 'auth.phone' | t }} <span class="hint">({{ 'common.optional' | t }})</span></label>
            <input id="phone" class="input" type="tel" formControlName="phoneNumber" autocomplete="tel" dir="ltr" />
          </div>
          <div class="field">
            <label for="password">{{ 'auth.password' | t }}</label>
            <input id="password" class="input" type="password" formControlName="password" autocomplete="new-password"
                   aria-describedby="pw-hint pw-err" />
            <span class="hint" id="pw-hint">{{ 'auth.passwordRules' | t }}</span>
            <app-field-error [control]="form.controls.password" [server]="serverErrors()['password']" id="pw-err" />
          </div>
          <button class="btn" type="submit" [disabled]="busy()">{{ 'auth.register' | t }}</button>
          <p class="alt">{{ 'auth.haveAccount' | t }} <a routerLink="/login">{{ 'auth.signIn' | t }}</a></p>
        </form>
      }
    </main>
  `,
})
export class Register {
  protected readonly i18n = inject(I18nService);
  private readonly auth = inject(AuthService);
  protected readonly busy = signal(false);
  protected readonly done = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});

  protected readonly form = inject(FormBuilder).nonNullable.group({
    fullName: ['', [Validators.required, Validators.maxLength(120)]],
    email: ['', [Validators.required, Validators.email]],
    phoneNumber: [''],
    password: ['', [Validators.required, Validators.pattern(PASSWORD_PATTERN)]],
  });

  protected submit(): void {
    if (!readyToSubmit(this.form)) return;
    this.busy.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    this.auth.register({ ...v, phoneNumber: nullIfEmpty(v.phoneNumber) }).subscribe({
      next: () => this.done.set(true),
      error: (e: unknown) => {
        const p = toProblem(e);
        this.serverErrors.set(p.errors ?? {});
        this.error.set(p.status === 0 ? this.i18n.t('errors.network') : p.title);
        this.busy.set(false);
      },
    });
  }
}
