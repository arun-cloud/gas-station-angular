import { ShiftReading } from '../../core/api/models';

/** Litres the meter moved, less test litres poured back. Null until a closing reading is entered. */
export function meterLitres(opening: number, closing: number | null, test: number): number | null {
  if (closing === null || Number.isNaN(closing)) return null;
  return Math.round((closing - opening - (test || 0)) * 1000) / 1000;
}

/** Meter litres not covered by invoices. Positive means fuel left the pump without a sale. */
export function unbilledLitres(r: Pick<ShiftReading, 'invoicedLitres'>, meter: number | null): number | null {
  return meter === null ? null : Math.round((meter - r.invoicedLitres) * 1000) / 1000;
}

/** Counted − expected, rounded to cents. */
export function cashVariance(counted: number, expected: number): number {
  return Math.round((counted - expected) * 100) / 100;
}
