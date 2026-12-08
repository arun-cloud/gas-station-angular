import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { TranslationKey } from '../../core/i18n/en';
import { I18nService } from '../../core/i18n/i18n.service';

/** A label printed in Arabic and English side by side, each isolated so punctuation stays with its language. */
@Component({
  selector: 'app-bi',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<bdi lang="ar">{{ ar() }}</bdi><span class="sep" aria-hidden="true"> | </span><bdi lang="en">{{ en() }}</bdi>`,
})
export class Bilingual {
  readonly k = input.required<TranslationKey>();
  private readonly i18n = inject(I18nService);
  protected readonly ar = computed(() => this.i18n.tIn('ar', this.k()));
  protected readonly en = computed(() => this.i18n.tIn('en', this.k()));
}
