import { ChangeDetectionStrategy, Component, ElementRef, effect, inject, input, output, viewChild } from '@angular/core';
import { I18nService } from '../../core/i18n/i18n.service';

/** Side sheet built on the native dialog element: focus trap, Escape to close and inert background for free. */
@Component({
  selector: 'app-sheet',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <dialog #dlg (close)="closed.emit()" [attr.aria-labelledby]="'sheet-title'">
      <header>
        <h2 id="sheet-title">{{ heading() }}</h2>
        <button type="button" class="x" (click)="dlg.close()" [attr.aria-label]="i18n.t('common.close')"><svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><path d="M6 6l12 12M18 6L6 18"/></svg></button>
      </header>
      <div class="body"><ng-content /></div>
    </dialog>
  `,
  styles: `
    dialog {
      margin: 0; margin-inline-start: auto; height: 100dvh; max-height: none;
      width: min(34rem, 100vw); border: 0; padding: 0;
      background: var(--lane); color: var(--asphalt);
      border-inline-start: 6px solid var(--canopy);
    }
    dialog::backdrop { background: rgb(14 59 67 / 0.45); }
    header { display: flex; justify-content: space-between; align-items: center; padding: var(--s-5); border-bottom: 1px solid var(--kerb); }
    .x { display: inline-flex; min-width: 2.75rem; min-height: 2.75rem; align-items: center; justify-content: center; background: none; border: 0; cursor: pointer; color: var(--asphalt-muted); padding: var(--s-1) var(--s-2); }
    .body { padding: var(--s-5); }
  `,
})
export class Sheet {
  protected readonly i18n = inject(I18nService);
  readonly heading = input.required<string>();
  readonly open = input(false);
  readonly closed = output<void>();
  private readonly dlg = viewChild.required<ElementRef<HTMLDialogElement>>('dlg');

  constructor() {
    effect(() => {
      const el = this.dlg().nativeElement;
      if (this.open() && !el.open) el.showModal();
      if (!this.open() && el.open) el.close();
    });
  }
}
