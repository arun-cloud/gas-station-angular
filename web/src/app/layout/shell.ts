import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../core/auth/auth.service';
import { EnumLabelPipe, I18nService, TranslatePipe } from '../core/i18n/i18n.service';
import { SessionStore } from '../core/state/session-store';
import { TranslationKey } from '../core/i18n/en';
import { UserRole } from '../core/api/models';
import { AlertsStore } from '../features/insights/alerts-store';

interface NavItem {
  path: string;
  label: TranslationKey;
  roles: readonly UserRole[];
}

interface NavGroup {
  label: TranslationKey;
  items: readonly NavItem[];
}

const ALL: readonly UserRole[] = ['Admin', 'Manager', 'Cashier'];
const MANAGERS: readonly UserRole[] = ['Admin', 'Manager'];
const ADMIN: readonly UserRole[] = ['Admin'];

/** Navigation grouped by where the work happens: at the pumps, around the station, in the office, in admin. */
const NAV: readonly NavGroup[] = [
  {
    label: 'nav.groupPumps',
    items: [
      { path: '/', label: 'nav.dashboard', roles: ALL },
      { path: '/shift', label: 'nav.shift', roles: ALL },
      { path: '/sales/new', label: 'nav.newSale', roles: ALL },
      { path: '/sales', label: 'nav.sales', roles: ALL },
      { path: '/notifications', label: 'nav.notifications', roles: ALL },
    ],
  },
  {
    label: 'nav.groupStation',
    items: [
      { path: '/station', label: 'nav.station', roles: ALL },
      { path: '/prices', label: 'nav.prices', roles: ALL },
      { path: '/stock', label: 'nav.stock', roles: ALL },
      { path: '/fuel-order', label: 'nav.fuelOrder', roles: ALL },
      { path: '/maintenance', label: 'nav.maintenance', roles: ALL },
      { path: '/calibration', label: 'nav.calibration', roles: MANAGERS },
    ],
  },
  {
    label: 'nav.groupOffice',
    items: [
      { path: '/reconciliation', label: 'nav.reconciliation', roles: MANAGERS },
      { path: '/money', label: 'nav.money', roles: MANAGERS },
      { path: '/cash', label: 'nav.cash', roles: MANAGERS },
      { path: '/bank', label: 'nav.bank', roles: MANAGERS },
      { path: '/purchases', label: 'nav.purchases', roles: MANAGERS },
      { path: '/payables', label: 'nav.payables', roles: MANAGERS },
      { path: '/expenses', label: 'nav.expenses', roles: MANAGERS },
      { path: '/suppliers', label: 'nav.suppliers', roles: MANAGERS },
      { path: '/reports', label: 'nav.reports', roles: MANAGERS },
      { path: '/zatca', label: 'nav.zatca', roles: MANAGERS },
    ],
  },
  {
    label: 'nav.groupAdmin',
    items: [
      { path: '/branches', label: 'nav.branches', roles: ADMIN },
      { path: '/users', label: 'nav.users', roles: ADMIN },
      { path: '/audit', label: 'nav.audit', roles: ADMIN },
      { path: '/zatca/setup', label: 'nav.zatcaSetup', roles: ADMIN },
      { path: '/settings', label: 'nav.settings', roles: MANAGERS },
    ],
  },
];

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, TranslatePipe, EnumLabelPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
})
export class Shell {
  protected readonly auth = inject(AuthService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly alerts = inject(AlertsStore);
  protected readonly menuOpen = signal(false);

  protected readonly nav = computed(() =>
    NAV.map((g) => ({ label: g.label, items: g.items.filter((n) => this.auth.hasRole(n.roles)) })).filter((g) => g.items.length > 0));

  protected onBranchChange(event: Event): void {
    this.session.selectBranch((event.target as HTMLSelectElement).value);
  }
}
