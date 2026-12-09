import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { of } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { BranchOverview, PagedResult, TankLevel, UserListItem } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { SessionStore } from '../../core/state/session-store';
import { BranchRequired } from '../../core/state/branch-required';
import { FORMAT_PIPES, Formatter } from '../../core/format/format';
import { ColumnChart, ColumnPoint } from '../../shared/ui/column-chart';
import { PageHeader } from '../../shared/ui/page-header';
import { StateView } from '../../shared/ui/state-view';
import { loadable, loadableFor } from '../../shared/ui/loadable';
import { InsightsApi } from '../insights/insights-api';

/** The Today page: the day's takings, the last two weeks, tank levels, alerts and, for managers, money owed and held. */
@Component({
  selector: 'app-dashboard',
  imports: [PageHeader, StateView, BranchRequired, TranslatePipe, RouterLink, ColumnChart, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class Dashboard {
  protected readonly auth = inject(AuthService);
  protected readonly session = inject(SessionStore);
  protected readonly i18n = inject(I18nService);
  private readonly api = inject(ApiService);
  private readonly insights = inject(InsightsApi);
  private readonly fmt = inject(Formatter);

  protected readonly board = loadableFor(() => this.session.branch()?.id ?? null, (id) => this.insights.dashboard(id));
  protected readonly overview = loadable(() =>
    this.auth.isManagerOrAdmin() && this.session.branches().length > 1 ? this.insights.overview() : of<BranchOverview[]>([]));

  protected readonly points = computed<ColumnPoint[]>(() =>
    (this.board.value()?.last14Days ?? []).map((d) => ({
      key: d.day,
      label: d.day.slice(8),
      value: d.total,
      detail: this.i18n.t('reports.dayDetail', { day: this.fmt.date(d.day), total: this.fmt.money(d.total), cur: this.currency(), litres: this.fmt.litres(d.litres, 0) }),
    })));
  protected readonly moneyTick = (v: number) => (v >= 10_000 ? `${Math.round(v / 1000)}K` : this.fmt.number(v, 0));

  protected readonly pending = loadable(() =>
    this.auth.isAdmin()
      ? this.api.get<PagedResult<UserListItem>>('/api/users', { status: 'Pending', pageSize: 5 })
      : of(null),
  );

  protected currency(): string { return this.session.settings()?.currency ?? ''; }
  protected fill(t: TankLevel): number { return t.capacity ? Math.min(100, (t.level / t.capacity) * 100) : 0; }
  protected minMark(t: TankLevel): number { return t.capacity ? (t.minLevel / t.capacity) * 100 : 0; }
  protected isLow(t: TankLevel): boolean { return t.level <= t.minLevel; }
  protected fuelName(t: TankLevel): string { return this.i18n.localName({ name: t.fuelName, nameAr: t.fuelNameAr }); }
  protected openBranch(o: BranchOverview): void { this.session.selectBranch(o.branchId); }
}
