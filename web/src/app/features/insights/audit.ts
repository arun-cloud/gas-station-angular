import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { AuditChange, AuditLogEntry } from '../../core/api/models';
import { FORMAT_PIPES } from '../../core/format/format';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { TranslationKey, en } from '../../core/i18n/en';
import { SessionStore } from '../../core/state/session-store';
import { loadable, loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { StateView } from '../../shared/ui/state-view';
import { AuditFilter, InsightsApi } from './insights-api';

const ACTIONS = ['Created', 'Updated', 'Deleted', 'SignedIn', 'SignInFailed'] as const;

/** Who changed what, when: every create, update and delete of business records, plus sign-ins. Admins only. */
@Component({
  selector: 'app-audit',
  imports: [TranslatePipe, PageHeader, StateView, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './audit.html',
  styleUrl: './insights.scss',
})
export class AuditPage {
  private readonly api = inject(InsightsApi);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);

  protected readonly actions = ACTIONS;
  protected readonly filter = signal<AuditFilter>({ page: 1 });
  protected readonly log = loadableFor(() => this.filter(), (q) => this.api.auditLogs(q));
  protected readonly types = loadable(() => this.api.auditEntityTypes());
  protected readonly empty = computed(() => this.log.status() === 'ready' && !this.log.value()?.items.length);
  protected readonly page = computed(() => this.filter().page ?? 1);

  protected set(patch: Partial<AuditFilter>): void {
    this.filter.update((f) => ({ ...f, ...patch, page: patch.page ?? 1 }));
  }
  protected str(v: string): string | undefined { return v === '' ? undefined : v; }

  protected entityLabel(type: string): string {
    const key = `entity.${type}`;
    return key in en ? this.i18n.t(key as TranslationKey) : type;
  }
  protected actionLabel(a: string): string {
    const key = `auditAction.${a}`;
    return key in en ? this.i18n.t(key as TranslationKey) : a;
  }
  protected actionClass(a: string): string {
    return a === 'Deleted' || a === 'SignInFailed' ? 'status--halt' : a === 'Created' || a === 'SignedIn' ? 'status--go' : 'status--wait';
  }
  protected branchCode(id: string | null): string {
    return id ? (this.session.branches().find((b) => b.id === id)?.code ?? '—') : '—';
  }
  protected changes(e: AuditLogEntry): [string, AuditChange][] {
    return Object.entries(e.changes);
  }
  protected shortId(id: string): string { return id.length > 8 ? id.slice(0, 8) : id; }
}
