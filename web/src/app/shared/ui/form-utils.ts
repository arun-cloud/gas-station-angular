import { FormGroup } from '@angular/forms';
import { ApiProblem } from '../../core/api/models';

/** Server validation errors keyed by field name (camelCase, as the API returns them). */
export type ServerErrors = Record<string, string[]>;

export function serverErrorsOf(problem: ApiProblem): ServerErrors {
  return problem.errors ?? {};
}

/** Marks every control touched so errors show, and returns whether the form can be submitted. */
export function readyToSubmit(form: FormGroup): boolean {
  form.markAllAsTouched();
  return form.valid;
}

/** Converts empty strings to null so optional API fields stay null. */
export function nullIfEmpty(value: string | null | undefined): string | null {
  const v = value?.trim();
  return v ? v : null;
}
