import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../core/auth/auth.service';
import { EnumLabelPipe, I18nService, TranslatePipe } from '../core/i18n/i18n.service';
import { SessionStore } from '../core/state/session-store';
import { TranslationKey } from '../core/i18n/en';
import { UserRole } from '../core/api/models';

interface NavItem {
  path: string;
  label: TranslationKey;
  roles: readonly UserRole[];
}

const NAV: readonly NavItem[] = [
  { path: '/', label: 'nav.dashboard', roles: ['Admin', 'Manager', 'Cashier'] },
  { path: '/sales/new', label: 'nav.newSale', roles: ['Admin', 'Manager', 'Cashier'] },
  { path: '/sales', label: 'nav.sales', roles: ['Admin', 'Manager', 'Cashier'] },
  { path: '/station', label: 'nav.station', roles: ['Admin', 'Manager', 'Cashier'] },
  { path: '/prices', label: 'nav.prices', roles: ['Admin', 'Manager', 'Cashier'] },
  { path: '/calibration', label: 'nav.calibration', roles: ['Admin', 'Manager'] },
  { path: '/branches', label: 'nav.branches', roles: ['Admin'] },
  { path: '/users', label: 'nav.users', roles: ['Admin'] },
  { path: '/settings', label: 'nav.settings', roles: ['Admin', 'Manager'] },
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
  protected readonly menuOpen = signal(false);

  protected readonly nav = computed(() => NAV.filter((n) => this.auth.hasRole(n.roles)));

  protected onBranchChange(event: Event): void {
    this.session.selectBranch((event.target as HTMLSelectElement).value);
  }
}
