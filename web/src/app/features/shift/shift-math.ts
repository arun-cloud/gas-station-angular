import { Shift, ShiftReading } from '../../core/api/models';
import { previewSale } from '../sales/sale-math';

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

export interface MeterTotals {
  /** Fuel sold in the shift: till invoices plus the litres only the meters saw. */
  sales: number;
  litres: number;
  /** What the drawer should hold: float + sales − card − drops. */
  expected: number;
}

/** Live figures for a shift-totals branch. The server works the same sums out again at close. */
export function meterTotals(
  s: Pick<Shift, 'readings' | 'sales' | 'cash'>, meters: ReadonlyMap<string, number | null>, card: number, vatRate: number, pricesIncludeVat: boolean,
): MeterTotals {
  let sales = s.sales.total;
  let litres = s.sales.litres;
  for (const r of s.readings) {
    const rest = unbilledLitres(r, meters.get(r.nozzleId) ?? null) ?? 0;
    if (rest <= 0) continue;
    litres += rest;
    sales += previewSale('litres', rest, r.unitPrice ?? 0, vatRate, pricesIncludeVat)?.total ?? 0;
  }
  const cents = (v: number) => Math.round(v * 100) / 100;
  return { sales: cents(sales), litres: Math.round(litres * 1000) / 1000, expected: cents(s.cash.openingFloat + sales - card - s.cash.drops) };
}

/** A reading as the wheels of a pump counter: at least six whole digits, then two for part litres. */
export function meterDigits(reading: number): { digit: string; part: boolean }[] {
  const [whole, part] = reading.toFixed(2).split('.');
  return [...whole.padStart(6, '0')].map((digit) => ({ digit, part: false })).concat([...part].map((digit) => ({ digit, part: true })));
}
