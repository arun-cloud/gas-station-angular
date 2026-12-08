import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { ApiService } from '../api/api.service';
import { BranchSummary, CompanySettings } from '../api/models';
import { AuthService } from '../auth/auth.service';
import { I18nService } from '../i18n/i18n.service';

const BRANCH_KEY = 'gs.branch';

/** App-wide context that every screen needs: company settings and the selected branch. */
@Injectable({ providedIn: 'root' })
export class SessionStore {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly i18n = inject(I18nService);

  readonly settings = signal<CompanySettings | null>(null);
  readonly branches = computed<BranchSummary[]>(() => this.auth.user()?.branches ?? []);
  private readonly selectedId = signal<string | null>(localStorage.getItem(BRANCH_KEY));

  /** The branch the user is working in. Falls back to their first branch. */
  readonly branch = computed<BranchSummary | null>(() => {
    const list = this.branches();
    return list.find((b) => b.id === this.selectedId()) ?? list[0] ?? null;
  });

  constructor() {
    effect(() => {
      if (this.auth.isSignedIn()) this.loadSettings();
      else this.settings.set(null);
    });
  }

  selectBranch(id: string): void {
    localStorage.setItem(BRANCH_KEY, id);
    this.selectedId.set(id);
  }

  loadSettings(): void {
    this.api.get<CompanySettings>('/api/company/settings').subscribe({
      next: (s) => {
        this.settings.set(s);
        this.i18n.applyDefault(s.defaultLanguage);
      },
      error: () => this.settings.set(null),
    });
  }
}
