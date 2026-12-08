import { Component, inject, input } from '@angular/core';
import { AbstractControl } from '@angular/forms';
import { I18nService } from '../../core/i18n/i18n.service';
import { TranslationKey } from '../../core/i18n/en';

const MESSAGES: Record<string, TranslationKey> = {
  required: 'validation.required',
  email: 'validation.email',
  minlength: 'validation.minlength',
  maxlength: 'validation.maxlength',
  pattern: 'validation.pattern',
  min: 'validation.range',
  max: 'validation.range',
};

/**
 * Shows a server error for the field if there is one, otherwise the first client-side error
 * once the user has touched the control. Uses default change detection so it follows form events.
 */
@Component({
  selector: 'app-field-error',
  template: `@if (message; as m) { <span class="error" [id]="id()">{{ m }}</span> }`,
})
export class FieldError {
  private readonly i18n = inject(I18nService);
  readonly control = input.required<AbstractControl>();
  readonly server = input<string[] | undefined>();
  readonly id = input<string>('');

  protected get message(): string | null {
    const serverMsg = this.server()?.[0];
    if (serverMsg) return serverMsg;
    const c = this.control();
    if (!c.errors || !(c.touched || c.dirty)) return null;
    return this.i18n.t(MESSAGES[Object.keys(c.errors)[0]] ?? 'validation.pattern');
  }
}
