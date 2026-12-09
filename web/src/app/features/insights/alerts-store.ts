import { DestroyRef, Injectable, effect, inject, signal, untracked } from '@angular/core';
import { Subscription, timer } from 'rxjs';
import { switchMap } from 'rxjs/operators';
import { UnreadCount } from '../../core/api/models';
import { SessionStore } from '../../core/state/session-store';
import { InsightsApi } from './insights-api';

/** How often the top bar asks for the unread alert count. The server scans every few minutes, so this is plenty. */
const POLL_MS = 60_000;

/** Unread alert count for the selected branch, polled for the top-bar bell. */
@Injectable({ providedIn: 'root' })
export class AlertsStore {
  private readonly api = inject(InsightsApi);
  private readonly session = inject(SessionStore);
  readonly unread = signal<UnreadCount>({ count: 0, critical: 0 });
  private sub?: Subscription;

  constructor() {
    effect(() => {
      const id = this.session.branch()?.id ?? null;
      untracked(() => this.start(id));
    });
    inject(DestroyRef).onDestroy(() => this.sub?.unsubscribe());
  }

  /** Ask again now, e.g. after the user reads alerts. */
  refresh(): void {
    this.start(this.session.branch()?.id ?? null);
  }

  private start(branchId: string | null): void {
    this.sub?.unsubscribe();
    if (!branchId) {
      this.unread.set({ count: 0, critical: 0 });
      return;
    }
    this.sub = timer(0, POLL_MS)
      .pipe(switchMap(() => this.api.unreadCount(branchId)))
      // A failed poll keeps the last count; the next tick tries again.
      .subscribe({ next: (c) => this.unread.set(c), error: () => undefined });
  }
}
