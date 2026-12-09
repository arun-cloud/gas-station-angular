import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ZatcaCheck, ZatcaIssue } from '../../core/api/models';
import { FORMAT_PIPES } from '../../core/format/format';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { TranslationKey } from '../../core/i18n/en';
import { BranchRequired } from '../../core/state/branch-required';
import { businessDayOf } from '../../core/state/business-day';
import { SessionStore } from '../../core/state/session-store';
import { loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { StateView } from '../../shared/ui/state-view';
import { InsightsApi } from '../insights/insights-api';
import { addDays, presetRange, rangeDays } from '../insights/report-math';
import { zatcaCheckKey, zatcaHelpKey, zatcaStatusClass, zatcaStatusKey } from './zatca-text';

type Preset = 'last7' | 'thisMonth' | 'last30' | 'last90';
const MAX_DAYS = 92;

/** E-invoicing monitor: seller details and the branch's invoices checked against the ZATCA rules the app enforces. */
@Component({
  selector: 'app-zatca',
  imports: [TranslatePipe, PageHeader, StateView, BranchRequired, RouterLink, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './zatca.html',
  styleUrls: ['../insights/insights.scss', './zatca.scss'],
})
export class ZatcaPage {
  private readonly api = inject(InsightsApi);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);

  protected readonly presets: readonly Preset[] = ['last7', 'thisMonth', 'last30', 'last90'];
  protected readonly today = computed(() => {
    const s = this.session.settings();
    return s ? businessDayOf(new Date(), s.timeZone, s.businessDayCutoff) : new Date().toISOString().slice(0, 10);
  });
  protected readonly from = signal(addDays(this.today(), -29));
  protected readonly to = signal(this.today());

  protected readonly rangeError = computed<TranslationKey | null>(() => {
    if (!this.from() || !this.to()) return 'reports.rangeMissing';
    if (this.to() < this.from()) return 'reports.rangeBackwards';
    if (rangeDays(this.from(), this.to()) > MAX_DAYS) return 'zatca.rangeTooLong';
    return null;
  });

  protected readonly report = loadableFor(
    () => {
      const b = this.session.branch();
      return b && !this.rangeError() ? { branchId: b.id, from: this.from(), to: this.to() } : null;
    },
    (q) => this.api.zatca(q),
  );

  /** Checks that need action (fail or warning), across seller and invoices. */
  protected readonly needAction = computed(() => {
    const r = this.report.value();
    return r ? [...r.seller, ...r.invoiceChecks].filter((c) => c.status === 'Fail' || c.status === 'Warning') : [];
  });
  protected readonly failing = computed(() => this.needAction().filter((c) => c.status === 'Fail').length);

  protected range(p: Preset): { from: string; to: string } {
    const t = this.today();
    switch (p) {
      case 'last7': return { from: addDays(t, -6), to: t };
      case 'thisMonth': return presetRange('thisMonth', t);
      case 'last30': return { from: addDays(t, -29), to: t };
      case 'last90': return { from: addDays(t, -89), to: t };
    }
  }
  protected presetKey(p: Preset): TranslationKey {
    const keys: Record<Preset, TranslationKey> = { last7: 'zatca.last7', thisMonth: 'reports.thisMonth', last30: 'reports.last30', last90: 'zatca.last90' };
    return keys[p];
  }
  protected isPreset(p: Preset): boolean {
    const r = this.range(p);
    return r.from === this.from() && r.to === this.to();
  }
  protected applyPreset(p: Preset): void {
    const r = this.range(p);
    this.from.set(r.from);
    this.to.set(r.to);
  }
  protected setFrom(v: string): void { this.from.set(v); }
  protected setTo(v: string): void { this.to.set(v); }

  protected name(c: ZatcaCheck): TranslationKey { return zatcaCheckKey(c.code); }
  protected help(c: ZatcaCheck): TranslationKey { return zatcaHelpKey(c.code, c.status); }
  protected statusKey(c: ZatcaCheck): TranslationKey { return zatcaStatusKey(c.status); }
  protected statusClass(c: ZatcaCheck): string { return 'status ' + zatcaStatusClass(c.status); }
  protected hasExamples(c: ZatcaCheck): boolean { return c.status !== 'Pass' && c.examples.some((e) => e.invoiceNumber || e.detail); }

  /** One line per example: the invoice, a missing number, or the value that failed. */
  protected exampleText(c: ZatcaCheck, e: ZatcaIssue): string {
    if (c.code === 'sequence') return this.i18n.t('zatca.ex.missing', { n: e.detail ?? '' });
    if (c.code === 'chain') return this.i18n.t(e.detail === 'link' ? 'zatca.ex.link' : 'zatca.ex.content');
    if (c.code === 'buyerVat') return e.detail ? this.i18n.t('zatca.ex.badVat', { v: e.detail }) : this.i18n.t('zatca.ex.noVat');
    if (c.code === 'sellerVat') return this.i18n.t('zatca.ex.badVat', { v: e.detail ?? '' });
    return e.detail ?? '';
  }
}
