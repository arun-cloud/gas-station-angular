import { describe, expect, it } from 'vitest';
import { DayReconciliation } from '../../core/api/models';
import { closeOutChecks } from './close-out';

function day(over: Partial<DayReconciliation> = {}): DayReconciliation {
  return {
    branchId: 'b', businessDay: '2026-12-07', isClosed: false, closedAt: null, closedBy: null, notes: null,
    sales: { from: '', to: '', totals: { count: 0, litres: 0, net: 0, vat: 0, total: 0 }, byFuel: [], byPayment: [], voided: 0 },
    shifts: [], meterLitres: 0, invoicedLitres: 0, unbilledLitres: 0, expectedCash: 0, countedCash: 0, cashVariance: 0,
    bankedAmount: 0, deliveredLitres: 0, deliveries: 0, wetStock: [], blockers: [], wetStockTolerancePercent: 0.5,
    ...over,
  };
}

const shift = (status: 'Open' | 'Closed') => ({
  id: status, number: 1, status, expectedCash: 100, countedCash: 100, cashVariance: 0, meterLitres: 10, invoicedLitres: 10,
});

describe('closeOutChecks', () => {
  it('reports nothing to check on an empty day', () => {
    expect(closeOutChecks(day(), 5).map((c) => c.state)).toEqual(['none', 'none', 'none', 'none']);
  });

  it('warns when a shift is still open', () => {
    const c = closeOutChecks(day({ shifts: [shift('Closed'), shift('Open')] }), 5);
    expect(c[0]).toEqual({ key: 'shifts', state: 'warn', params: { closed: 1, total: 2 } });
  });

  it('tolerates a litre of unbilled meter movement but not more', () => {
    expect(closeOutChecks(day({ meterLitres: 100, invoicedLitres: 99.5, unbilledLitres: 0.5 }), 5)[1].state).toBe('ok');
    expect(closeOutChecks(day({ meterLitres: 100, invoicedLitres: 90, unbilledLitres: 10 }), 5)[1].state).toBe('warn');
  });

  it('scales the cash tolerance with the number of closed shifts', () => {
    const two = [shift('Closed'), shift('Closed')];
    expect(closeOutChecks(day({ shifts: two, cashVariance: -9 }), 5)[2].state).toBe('ok');
    expect(closeOutChecks(day({ shifts: two, cashVariance: -11 }), 5)[2].state).toBe('warn');
  });
});
