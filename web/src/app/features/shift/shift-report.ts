import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { Shift, ShiftReading } from '../../core/api/models';
import { FORMAT_PIPES } from '../../core/format/format';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { SessionStore } from '../../core/state/session-store';
import { loadable } from '../../shared/ui/loadable';
import { SalesApi } from '../sales/sales-api';
import { unbilledLitres } from './shift-math';

/** Read-only shift sheet: meters, cash and sales for one shift. */
@Component({
  selector: 'app-shift-report',
  imports: [TranslatePipe, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './shift-report.html',
  styleUrl: './shift-report.scss',
})
export class ShiftReport {
  readonly shift = input.required<Shift>();
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);

  private readonly methods = loadable(() => inject(SalesApi).paymentMethods());

  protected methodName(code: string): string {
    if (code === 'CARD') return this.i18n.t('shift.cardMachine');
    const m = this.methods.value()?.find((x) => x.code === code);
    return m ? this.i18n.localName(m) : code;
  }

  protected unbilled(r: ShiftReading): number | null {
    return unbilledLitres(r, r.meterLitres);
  }
}
