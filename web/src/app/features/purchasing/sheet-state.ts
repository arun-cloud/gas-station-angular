import { signal } from '@angular/core';
import { Observable } from 'rxjs';
import { toProblem } from '../../core/api/api.service';
import { ServerErrors } from '../../shared/ui/form-utils';

/** Busy flag and server errors for one sheet form, plus a submit helper that fills them. */
export class SheetState {
  readonly busy = signal(false);
  readonly formError = signal<string | null>(null);
  readonly serverErrors = signal<ServerErrors>({});

  reset(): void {
    this.busy.set(false);
    this.formError.set(null);
    this.serverErrors.set({});
  }

  run<T>(req: Observable<T>, done: (value: T) => void): void {
    this.busy.set(true);
    this.formError.set(null);
    req.subscribe({
      next: (v) => {
        this.busy.set(false);
        done(v);
      },
      error: (e: unknown) => {
        const p = toProblem(e);
        this.busy.set(false);
        this.serverErrors.set(p.errors ?? {});
        this.formError.set(p.title);
      },
    });
  }
}
