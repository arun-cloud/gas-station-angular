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
    span { display: block; padding: var(--s-3) var(--s-5); background: var(--asphalt); color: var(--lane); font-weight: 500; border-radius: var(--radius-control); box-shadow: 0 8px 24px rgb(16 40 30 / 0.18); }
  `,
})
export class Toast {
  protected readonly toast = inject(ToastService);
}
