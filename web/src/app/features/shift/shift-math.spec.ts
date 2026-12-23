import { ShiftReading } from '../../core/api/models';
import { describe, expect, it } from 'vitest';
import { cashVariance, meterDigits, meterLitres, meterTotals, unbilledLitres } from './shift-math';

describe('shift math', () => {
  it('subtracts test litres from the meter movement', () => {
    expect(meterLitres(1000, 1015.5, 0.5)).toBe(15);
    expect(meterLitres(1000, null, 0)).toBeNull();
  });
  it('reports litres pumped without an invoice', () => {
    expect(unbilledLitres({ invoicedLitres: 12 }, 15)).toBe(3);
  });
  it('works out the 22 December close from the meters', () => {
    const reading = (nozzleId: string, unitPrice: number, invoicedLitres = 0) => ({ nozzleId, unitPrice, invoicedLitres }) as ShiftReading;
    const s = {
      readings: [reading('91', 2.18), reading('95', 2.33)],
      sales: { count: 0, litres: 0, net: 0, vat: 0, total: 0 },
      cash: { openingFloat: 0, cashSales: 0, drops: 0, expected: 0, counted: null, variance: null },
    };
    expect(meterTotals(s, new Map([['91', 4963], ['95', 2430]]), 10738, 15, true)).toEqual({ sales: 16481.24, litres: 7393, expected: 5743.24 });
  });
  it('shows a reading digit by digit, like the pump counter', () => {
    const d = meterDigits(38454.3);
    expect(d.map((x) => x.digit).join('')).toBe('03845430');
    expect(d.filter((x) => x.part)).toHaveLength(2);
  });
  it('does not count till sales twice', () => {
    const s = {
      readings: [{ nozzleId: '91', unitPrice: 2, invoicedLitres: 30 } as ShiftReading],
      sales: { count: 1, litres: 30, net: 0, vat: 0, total: 60 },
      cash: { openingFloat: 100, cashSales: 60, drops: 50, expected: 110, counted: null, variance: null },
    };
    expect(meterTotals(s, new Map([['91', 100]]), 20, 15, true)).toEqual({ sales: 200, litres: 100, expected: 230 });
    expect(meterTotals(s, new Map(), 0, 15, true).sales).toBe(60);
  });
  it('rounds the cash variance to cents', () => {
    expect(cashVariance(121.8, 121.8)).toBe(0);
    expect(cashVariance(80, 100.004)).toBe(-20);
  });
});
