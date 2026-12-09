import { describe, expect, it } from 'vitest';
import { orderTotals, receivedShare, vatOn } from './order-math';

describe('order math', () => {
  it('totals lines with VAT on the rounded net', () => {
    expect(orderTotals([{ orderedLitres: 10000, unitCost: 2 }, { orderedLitres: 3333, unitCost: 2.0101 }], 15))
      .toEqual({ net: 26699.66, vat: 4004.95, total: 30704.61 });
  });
  it('treats empty inputs as zero', () => {
    expect(orderTotals([{ orderedLitres: null, unitCost: 2 }], 15)).toEqual({ net: 0, vat: 0, total: 0 });
  });
  it('caps the received share between 0 and 1', () => {
    expect(receivedShare(1000, 500)).toBe(0.5);
    expect(receivedShare(1000, 1200)).toBe(1);
    expect(receivedShare(0, 10)).toBe(0);
  });
  it('computes VAT on a net amount', () => {
    expect(vatOn(1000, 15)).toBe(150);
  });
});
