import { DayReconciliation } from '../../core/api/models';

export type CheckState = 'ok' | 'warn' | 'none';

export interface CloseOutCheck {
  key: 'shifts' | 'meters' | 'cash' | 'wetStock';
  state: CheckState;
  /** Translation params for the check's detail line. */
  params: Record<string, string | number>;
}

/** Litres of meter movement left unbilled before the check asks for attention. */
export const UNBILLED_LITRES_TOLERANCE = 1;

/**
 * The four questions a manager answers before closing a day: are all shifts closed, did every litre
 * that left the pumps get invoiced, does the counted cash match, and do the tanks agree with the book.
 */
export function closeOutChecks(r: DayReconciliation, cashTolerance: number): CloseOutCheck[] {
  const open = r.shifts.filter((s) => s.status === 'Open').length;
  const closedShifts = r.shifts.length - open;
  const flagged = r.wetStock.filter((w) => w.flag !== 'Ok').length;
  const cashTol = cashTolerance * Math.max(1, closedShifts);
  return [
    {
      key: 'shifts',
      state: r.shifts.length === 0 ? 'none' : open > 0 ? 'warn' : 'ok',
      params: { closed: closedShifts, total: r.shifts.length },
    },
    {
      key: 'meters',
      state: r.meterLitres === 0 && r.invoicedLitres === 0 ? 'none'
        : Math.abs(r.unbilledLitres) > UNBILLED_LITRES_TOLERANCE ? 'warn' : 'ok',
      params: { meter: r.meterLitres, invoiced: r.invoicedLitres, unbilled: r.unbilledLitres },
    },
    {
      key: 'cash',
      state: closedShifts === 0 ? 'none' : Math.abs(r.cashVariance) > cashTol ? 'warn' : 'ok',
      params: { expected: r.expectedCash, counted: r.countedCash, variance: r.cashVariance },
    },
    {
      key: 'wetStock',
      state: r.wetStock.length === 0 ? 'none' : flagged > 0 ? 'warn' : 'ok',
      params: { periods: r.wetStock.length, flagged },
    },
  ];
}
