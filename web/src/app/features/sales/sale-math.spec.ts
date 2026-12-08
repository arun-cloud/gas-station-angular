import { describe, expect, it } from 'vitest';
import { previewSale } from './sale-math';

describe('previewSale', () => {
  it('splits VAT out of an inclusive litre sale like the server', () => {
    expect(previewSale('litres', 10, 2.18, 15, true)).toEqual({ litres: 10, total: 21.8, vat: 2.84 });
  });

  it('derives litres from an amount', () => {
    expect(previewSale('amount', 50, 2.18, 15, true)).toEqual({ litres: 22.936, total: 50, vat: 6.52 });
  });

  it('adds VAT when prices exclude it', () => {
    expect(previewSale('litres', 10, 2, 15, false)).toEqual({ litres: 10, total: 23, vat: 3 });
  });

  it('returns null for empty input', () => {
    expect(previewSale('amount', 0, 2.18, 15, true)).toBeNull();
  });
});
