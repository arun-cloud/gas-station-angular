import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { TranslatePipe } from '../../core/i18n/i18n.service';
import { TranslationKey } from '../../core/i18n/en';
import { PageHeader } from '../../shared/ui/page-header';

interface Section { path: string; label: TranslationKey; hint: TranslationKey; adminOnly: boolean }

const SECTIONS: readonly Section[] = [
  { path: 'company', label: 'settings.company', hint: 'settings.companyHint', adminOnly: false },
  { path: 'general', label: 'settings.general', hint: 'settings.generalHint', adminOnly: false },
  { path: 'automation', label: 'settings.automation', hint: 'settings.automationHint', adminOnly: false },
  { path: 'fuels', label: 'settings.fuels', hint: 'settings.fuelsHint', adminOnly: false },
  { path: 'lists', label: 'settings.reference', hint: 'settings.referenceHint', adminOnly: false },
];

@Component({
  selector: 'app-settings-layout',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, TranslatePipe, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header [title]="'settings.title' | t" [subtitle]="'settings.subtitle' | t" />
    <div class="split">
      <nav [attr.aria-label]="'settings.title' | t">
        <ul>
          @for (s of sections(); track s.path) {
            <li>
              <a [routerLink]="s.path" routerLinkActive="on" ariaCurrentWhenActive="page">
                <span class="l">{{ s.label | t }}</span>
                <span class="h">{{ s.hint | t }}</span>
              </a>
            </li>
          }
        </ul>
      </nav>
      <section class="pane"><router-outlet /></section>
    </div>
  `,
  styles: `
    .split { display: grid; grid-template-columns: 14rem minmax(0, 1fr); gap: var(--s-6); align-items: start; }
    ul { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--s-1); }
    a { display: grid; gap: 2px; padding: var(--s-3) var(--s-4); text-decoration: none; color: var(--asphalt); border-inline-start: 4px solid transparent; border-radius: var(--radius-control); }
    a:hover { background: var(--lane); }
    a.on { background: var(--lane); border-inline-start-color: var(--canopy); }
    .l { font-weight: 600; }
    .h { font-size: var(--step--1); color: var(--asphalt-muted); }
    .pane { min-width: 0; }
    @media (max-width: 60rem) { .split { grid-template-columns: minmax(0, 1fr); } }
  `,
})
export class SettingsLayout {
  private readonly auth = inject(AuthService);
  protected readonly sections = computed(() => SECTIONS.filter((s) => !s.adminOnly || this.auth.isAdmin()));
}
