import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { of } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { PagedResult, UserListItem } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { businessDayOf } from '../../core/state/business-day';
import { SessionStore } from '../../core/state/session-store';
import { PageHeader } from '../../shared/ui/page-header';
import { loadable, loadableFor } from '../../shared/ui/loadable';
import { FORMAT_PIPES } from '../../core/format/format';
import { SalesApi } from '../sales/sales-api';

@Component({
  selector: 'app-dashboard',
  imports: [PageHeader, TranslatePipe, RouterLink, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class Dashboard {
  protected readonly auth = inject(AuthService);
  protected readonly session = inject(SessionStore);
  protected readonly i18n = inject(I18nService);
  private readonly api = inject(ApiService);
  private readonly sales = inject(SalesApi);

  protected readonly fuels = loadable(() => this.sales.fuels());
  protected fuelName(code: string): string {
    const f = this.fuels.value()?.find((x) => x.code === code);
    return f ? this.i18n.localName(f) : code;
  }
  protected readonly today = loadableFor(() => this.session.branch()?.id ?? null, (id) => this.sales.summary(id));

  protected readonly businessDay = computed(() => {
    const s = this.session.settings();
    return s ? businessDayOf(new Date(), s.timeZone, s.businessDayCutoff) : null;
  });

  protected readonly pending = loadable(() =>
    this.auth.isAdmin()
      ? this.api.get<PagedResult<UserListItem>>('/api/users', { status: 'Pending', pageSize: 5 })
      : of(null),
  );
}
