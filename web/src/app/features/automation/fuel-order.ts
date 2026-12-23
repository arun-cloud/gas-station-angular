import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FuelOrder, FuelOrderPlan } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { FORMAT_PIPES, Formatter } from '../../core/format/format';
import { I18nService, TranslatePipe, countForm } from '../../core/i18n/i18n.service';
import { BranchRequired } from '../../core/state/branch-required';
import { SessionStore } from '../../core/state/session-store';
import { loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { StateView } from '../../shared/ui/state-view';
import { wholeDays } from '../treasury/payment-math';
import { AutomationApi } from './automation-api';

/** Tells staff which fuel to order today and how much, so they don't have to call the owner. */
@Component({
  selector: 'app-fuel-order',
  imports: [RouterLink, TranslatePipe, PageHeader, StateView, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './fuel-order.html',
  styleUrl: './fuel-order.scss',
})
export class FuelOrderPage {
  private readonly api = inject(AutomationApi);
  private readonly fmt = inject(Formatter);
  protected readonly i18n = inject(I18nService);
  protected readonly auth = inject(AuthService);
  protected readonly session = inject(SessionStore);

  protected readonly plan = loadableFor(() => this.session.branch()?.id ?? null, (id) => this.api.orders(id));
  protected readonly empty = computed(() => this.plan.status() === 'ready' && !this.plan.value()?.fuels.length);
  protected readonly rough = computed(() => !!this.plan.value()?.fuels.some((f) => f.roughPace && f.perDay > 0));

  protected name(f: FuelOrder): string { return this.i18n.localName({ name: f.fuelName, nameAr: f.fuelNameAr }); }
  protected fill(f: FuelOrder): number { return f.capacity > 0 ? Math.min(100, Math.max(0, (f.level / f.capacity) * 100)) : 0; }
  protected room(f: FuelOrder): number { return Math.max(0, f.capacity - f.level); }

  protected lasts(f: FuelOrder): string {
    const n = wholeDays(f.daysLeft);
    return n === null || n === 0 ? this.i18n.t('order.lastsToday') : this.i18n.t(`order.lasts.${countForm(n)}`, { n });
  }
  protected covers(f: FuelOrder): string {
    const n = Math.max(1, wholeDays(f.coversDays) ?? 1);
    return this.i18n.t(`order.covers.${countForm(n)}`, { n });
  }
  /** The next order of a fuel that has enough for now. */
  protected later(f: FuelOrder, plan: FuelOrderPlan): string {
    if (!f.litres) return this.i18n.t('order.enough');
    const l = this.fmt.litres(f.litres, 0);
    const days = Math.round((Date.parse(f.orderOn) - Date.parse(plan.today)) / 86_400_000);
    return days === 1 ? this.i18n.t('order.tomorrow', { l }) : this.i18n.t('order.onDay', { d: this.fmt.date(f.orderOn), l });
  }
}
