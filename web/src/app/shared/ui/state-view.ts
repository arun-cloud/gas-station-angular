import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { ApiProblem } from '../../core/api/models';
import { TranslatePipe } from '../../core/i18n/i18n.service';
import { LoadStatus } from './loadable';

/**
 * Renders the loading, error, permission and empty states around a screen's content.
 * Content projects only when status is ready and the screen is not empty.
 */
@Component({
  selector: 'app-state-view',
  imports: [TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @switch (view()) {
      @case ('loading') {
        <div class="state" role="status" aria-live="polite">
          <span class="pump" aria-hidden="true"></span>{{ 'common.loading' | t }}
        </div>
      }
      @case ('forbidden') {
        <div class="state state--block" role="alert">{{ 'errors.forbidden' | t }}</div>
      }
      @case ('error') {
        <div class="state state--block" role="alert">
          <p>{{ errorText() | t }}</p>
          <button type="button" class="btn btn--quiet btn--small" (click)="retry.emit()">{{ 'common.retry' | t }}</button>
        </div>
      }
      @case ('empty') {
        <div class="state state--empty">
          <p>{{ emptyText() }}</p>
          <ng-content select="[empty-action]" />
        </div>
      }
      @default {
        <ng-content />
      }
    }
  `,
  styles: `
    .state { display: flex; align-items: center; gap: var(--s-3); padding: var(--s-6) var(--s-5); color: var(--asphalt-muted); }
    .state--block { flex-direction: column; align-items: start; background: var(--halt-soft); color: var(--halt); border-radius: var(--radius-panel); }
    .state--empty { flex-direction: column; align-items: start; background: var(--lane); border: 1px dashed var(--kerb); border-radius: var(--radius-panel); color: var(--asphalt); }
    .pump { width: 0.9rem; height: 0.9rem; border-radius: 2px; background: var(--amber); animation: blink 1s steps(2) infinite; }
    @keyframes blink { 50% { opacity: 0.2; } }
  `,
})
export class StateView {
  readonly status = input.required<LoadStatus>();
  readonly error = input<ApiProblem | null>(null);
  readonly empty = input(false);
  readonly emptyText = input('');
  readonly retry = output<void>();

  protected readonly view = computed(() => {
    const s = this.status();
    if (s === 'error') return this.error()?.status === 403 ? 'forbidden' : 'error';
    if (s === 'ready' && this.empty()) return 'empty';
    return s;
  });

  protected readonly errorText = computed(() => {
    const e = this.error();
    if (e?.status === 0) return 'errors.network' as const;
    if (e?.status === 404) return 'errors.notFound' as const;
    return 'errors.load' as const;
  });
}
