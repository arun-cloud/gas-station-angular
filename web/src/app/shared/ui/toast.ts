import { ChangeDetectionStrategy, Component, Injectable, inject, signal } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class ToastService {
  readonly message = signal<string | null>(null);
  private timer: ReturnType<typeof setTimeout> | undefined;

  show(text: string): void {
    clearTimeout(this.timer);
    this.message.set(text);
    this.timer = setTimeout(() => this.message.set(null), 3500);
  }
}

/** One polite live region for confirmations ("Changes saved"). */
@Component({
  selector: 'app-toast',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<div class="toast" role="status" aria-live="polite">@if (toast.message(); as m) { <span>{{ m }}</span> }</div>`,
  styles: `
    .toast { position: fixed; inset-block-end: var(--s-5); inset-inline-start: 50%; translate: -50% 0; z-index: 50; }
    :host-context([dir='rtl']) .toast { translate: 50% 0; }
    span { display: block; padding: var(--s-3) var(--s-5); background: var(--canopy); color: var(--lane); border-inline-start: 4px solid var(--amber); border-radius: var(--radius-control); }
  `,
})
export class Toast {
  protected readonly toast = inject(ToastService);
}
