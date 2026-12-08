import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { toProblem } from '../../core/api/api.service';
import { AuthService } from '../../core/auth/auth.service';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { FieldError } from '../../shared/ui/field-error';
import { readyToSubmit } from '../../shared/ui/form-utils';

@Component({
  selector: 'app-login',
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
      <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <h1>{{ 'auth.signInTitle' | t }}</h1>
        @if (error()) { <p class="alert" role="alert">{{ error() }}</p> }

        <div class="field">
          <label for="email">{{ 'auth.email' | t }}</label>
          <input id="email" class="input" type="email" formControlName="email" autocomplete="username" dir="ltr"
                 [attr.aria-invalid]="form.controls.email.invalid && form.controls.email.touched" aria-describedby="email-err" />
          <app-field-error [control]="form.controls.email" id="email-err" />
        </div>
        <div class="field">
          <label for="password">{{ 'auth.password' | t }}</label>
          <input id="password" class="input" type="password" formControlName="password" autocomplete="current-password"
                 [attr.aria-invalid]="form.controls.password.invalid && form.controls.password.touched" aria-describedby="pw-err" />
          <app-field-error [control]="form.controls.password" id="pw-err" />
        </div>
        <button class="btn" type="submit" [disabled]="busy()">{{ 'auth.signIn' | t }}</button>
        <p class="alt">{{ 'auth.noAccount' | t }} <a routerLink="/register">{{ 'auth.requestAccess' | t }}</a></p>
      </form>
    </main>
  `,
})
export class Login {
  protected readonly i18n = inject(I18nService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });

  protected submit(): void {
    if (!readyToSubmit(this.form)) return;
    this.busy.set(true);
    this.error.set(null);
    const { email, password } = this.form.getRawValue();
    this.auth.login(email, password).subscribe({
      next: () => {
        const back = this.route.snapshot.queryParamMap.get('returnUrl');
        void this.router.navigateByUrl(back && back.startsWith('/') ? back : '/');
      },
      error: (e: unknown) => {
        const p = toProblem(e);
        this.error.set(p.status === 0 ? this.i18n.t('errors.network') : p.title);
        this.busy.set(false);
      },
    });
  }
}
