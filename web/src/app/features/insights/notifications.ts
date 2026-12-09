import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AppNotification, NotificationSeverity } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { FORMAT_PIPES } from '../../core/format/format';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { TranslationKey } from '../../core/i18n/en';
import { BranchRequired } from '../../core/state/branch-required';
import { SessionStore } from '../../core/state/session-store';
import { loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { toProblem } from '../../core/api/api.service';
import { alertKindKey, alertText } from './alert-text';
import { zatcaCheckKey } from '../zatca/zatca-text';
import { AlertsStore } from './alerts-store';
import { InsightsApi } from './insights-api';
import { SalesApi } from '../sales/sales-api';
import { Formatter } from '../../core/format/format';
import { loadable } from '../../shared/ui/loadable';

type View = 'active' | 'all';

/** Alerts raised by the station checks: low tanks, cash and stock variances, overdue bills, meters and pump faults. */
@Component({
  selector: 'app-notifications',
  imports: [TranslatePipe, PageHeader, StateView, BranchRequired, RouterLink, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './notifications.html',
  styleUrl: './insights.scss',
})
export class NotificationsPage {
  private readonly api = inject(InsightsApi);
  private readonly store = inject(AlertsStore);
  private readonly toast = inject(ToastService);
  private readonly fmt = inject(Formatter);
  private readonly sales = inject(SalesApi);
  protected readonly fuels = loadable(() => this.sales.fuels());
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly auth = inject(AuthService);

  protected readonly view = signal<View>('active');
  protected readonly page = signal(1);
  protected readonly list = loadableFor(
    () => (this.session.branch() ? { b: this.session.branch()!.id, v: this.view(), p: this.page() } : null),
    (q) => this.api.notifications({ branchId: q.b, includeResolved: q.v === 'all', page: q.p }),
  );
  protected readonly empty = computed(() => this.list.status() === 'ready' && !this.list.value()?.items.length);
  protected readonly unread = computed(() => this.list.value()?.items.filter((n) => !n.isRead && !n.resolvedAt).length ?? 0);
  protected readonly scanning = signal(false);

  protected setView(v: View): void {
    this.view.set(v);
    this.page.set(1);
  }

  protected text(n: AppNotification): string {
    const t = alertText(n);
    return this.i18n.t(t.key, this.formatParams(t.params));
  }

  /** The scan stores plain values; show them in the user's language and the company's number format. */
  private formatParams(p: Record<string, string>): Record<string, string> {
    const out: Record<string, string> = { ...p };
    for (const k of ['litres', 'min']) if (p[k]) out[k] = this.fmt.litres(Number(p[k]), 0);
    if (p['amount']) out['amount'] = this.fmt.money(Number(p['amount']));
    for (const k of ['due', 'day']) if (p[k]) out[k] = this.fmt.date(p[k]);
    if (p['check']) out['check'] = this.i18n.t(zatcaCheckKey(p['check']));
    if (p['fuel']) {
      const f = this.fuels.value()?.find((x) => x.code === p['fuel']);
      if (f) out['fuel'] = this.i18n.localName(f);
    }
    return out;
  }
  protected kind(n: AppNotification): TranslationKey { return alertKindKey(n.kind); }
  protected severityKey(s: NotificationSeverity): TranslationKey {
    const keys: Record<NotificationSeverity, TranslationKey> = { Info: 'alertSev.Info', Warning: 'alertSev.Warning', Critical: 'alertSev.Critical' };
    return keys[s];
  }

  protected open(n: AppNotification): void {
    if (!n.isRead) this.read(n);
  }

  protected read(n: AppNotification): void {
    this.api.markRead(n.id).subscribe({
      next: () => {
        this.list.set({ ...this.list.value()!, items: this.list.value()!.items.map((x) => (x.id === n.id ? { ...x, isRead: true } : x)) });
        this.store.refresh();
      },
      error: (e: unknown) => this.toast.show(toProblem(e).title),
    });
  }

  protected readAll(): void {
    const b = this.session.branch();
    if (!b) return;
    this.api.markAllRead(b.id).subscribe({
      next: () => {
        this.list.reload();
        this.store.refresh();
        this.toast.show(this.i18n.t('alerts.allRead'));
      },
      error: (e: unknown) => this.toast.show(toProblem(e).title),
    });
  }

  /** Run the checks now instead of waiting for the next background scan. */
  protected scan(): void {
    const b = this.session.branch();
    if (!b) return;
    this.scanning.set(true);
    this.api.scan(b.id).subscribe({
      next: () => {
        this.scanning.set(false);
        this.list.reload();
        this.store.refresh();
        this.toast.show(this.i18n.t('alerts.checked'));
      },
      error: (e: unknown) => {
        this.scanning.set(false);
        this.toast.show(toProblem(e).title);
      },
    });
  }
}
