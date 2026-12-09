import { TranslationKey } from '../../core/i18n/en';
import { AppNotification, NotificationKind } from '../../core/api/models';

export interface AlertText { key: TranslationKey; params: Record<string, string> }

/** The sentence for an alert, chosen from its kind and the facts the scan stored with it. */
export function alertText(n: Pick<AppNotification, 'kind' | 'params'>): AlertText {
  const p = n.params;
  switch (n.kind) {
    case 'LowTank': return { key: 'alert.lowTank', params: pick(p, 'tank', 'fuel', 'litres', 'min') };
    case 'CashVariance':
      return { key: Number(p['amount']) < 0 ? 'alert.cashShort' : 'alert.cashOver', params: { shift: p['shift'] ?? '', day: p['day'] ?? '', amount: abs(p['amount']) } };
    case 'WetStockVariance':
      return { key: p['flag'] === 'Gain' ? 'alert.wetGain' : 'alert.wetLoss', params: { tank: p['tank'] ?? '', fuel: p['fuel'] ?? '', litres: abs(p['litres']) } };
    case 'OverdueBill': return { key: 'alert.overdueBill', params: pick(p, 'supplier', 'invoice', 'amount', 'due') };
    case 'CalibrationDue': return { key: p['failed'] === '1' ? 'alert.calFailed' : 'alert.calDue', params: pick(p, 'pump', 'nozzle') };
    case 'PumpFault': return { key: p['pump'] ? 'alert.pumpFault' : 'alert.fault', params: pick(p, 'pump', 'title') };
    case 'ZatcaIssue': return { key: 'alert.zatca', params: { check: p['check'] ?? '', count: p['count'] ?? '' } };
  }
}

/** Short label for the kind, used as the alert's heading and filter. */
export function alertKindKey(kind: NotificationKind): TranslationKey {
  const keys: Record<NotificationKind, TranslationKey> = {
    LowTank: 'alertKind.LowTank', CashVariance: 'alertKind.CashVariance', WetStockVariance: 'alertKind.WetStockVariance',
    OverdueBill: 'alertKind.OverdueBill', CalibrationDue: 'alertKind.CalibrationDue', PumpFault: 'alertKind.PumpFault',
    ZatcaIssue: 'alertKind.ZatcaIssue',
  };
  return keys[kind];
}

function pick(p: Record<string, string>, ...names: string[]): Record<string, string> {
  return Object.fromEntries(names.map((k) => [k, p[k] ?? '']));
}

function abs(v: string | undefined): string {
  return (v ?? '').replace(/^-/, '');
}
