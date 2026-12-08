import { describe, expect, it } from 'vitest';
import { cashVariance, meterLitres, unbilledLitres } from './shift-math';

describe('shift math', () => {
  it('subtracts test litres from the meter movement', () => {
    expect(meterLitres(1000, 1015.5, 0.5)).toBe(15);
    expect(meterLitres(1000, null, 0)).toBeNull();
  });
  it('reports litres pumped without an invoice', () => {
    expect(unbilledLitres({ invoicedLitres: 12 }, 15)).toBe(3);
  });
  it('rounds the cash variance to cents', () => {
    expect(cashVariance(121.8, 121.8)).toBe(0);
    expect(cashVariance(80, 100.004)).toBe(-20);
  });
});
