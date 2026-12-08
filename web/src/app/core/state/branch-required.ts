import { ChangeDetectionStrategy, Component } from '@angular/core';
import { TranslatePipe } from '../i18n/i18n.service';

/** Shown on branch screens when the user has no branch to work in. */
@Component({
  selector: 'app-branch-required',
  imports: [TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<p class="panel">{{ 'nav.noBranch' | t }}</p>`,
})
export class BranchRequired {}
