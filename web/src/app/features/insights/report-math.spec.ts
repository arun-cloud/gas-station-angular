import { describe, expect, it } from 'vitest';
import { DailyReport, DailyRow } from '../../core/api/models';
import { addDays, dailyCsv, dailyTotals, niceTicks, presetRange, rangeDays, toCsv } from './report-math';
import { alertText } from './alert-text';

describe('presetRange', () => {
  it('builds month ranges, including across a year end', () => {
    expect(presetRange('thisMonth', '2026-12-09')).toEqual({ from: '2026-12-01', to: '2026-12-09' });
    expect(presetRange('lastMonth', '2026-01-15')).toEqual({ from: '2025-12-01', to: '2025-12-31' });
    expect(presetRange('lastMonth', '2028-03-02')).toEqual({ from: '2028-02-01', to: '2028-02-29' });
    expect(presetRange('last30', '2026-12-09')).toEqual({ from: '2026-11-10', to: '2026-12-09' });
    expect(rangeDays('2026-11-10', '2026-12-09')).toBe(30);
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
  });
});

describe('toCsv', () => {
  it('quotes, escapes and defuses formulas', () => {
    const csv = toCsv(['a', 'b'], [['x,y', 'say "hi"'], ['=SUM(A1)', -5], [null, 1.5]]);
    expect(csv).toBe('﻿a,b\r\n"x,y","say ""hi"""\r\n\'=SUM(A1),-5\r\n,1.5\r\n');
  });
});

describe('niceTicks', () => {
  it('rounds to clean steps that cover the max', () => {
    expect(niceTicks(9_300)).toEqual([0, 2500, 5000, 7500, 10000]);
    expect(niceTicks(0)).toEqual([0]);
    expect(niceTicks(38)).toEqual([0, 10, 20, 30, 40]);
  });
});

describe('alertText', () => {
  it('picks the sentence from the kind and its facts', () => {
    expect(alertText({ kind: 'CashVariance', params: { shift: '3', day: '2026-12-08', amount: '-25.50' } }))
      .toEqual({ key: 'alert.cashShort', params: { shift: '3', day: '2026-12-08', amount: '25.50' } });
    expect(alertText({ kind: 'WetStockVariance', params: { tank: '1', fuel: 'G91', litres: '40', flag: 'Gain' } }).key).toBe('alert.wetGain');
    expect(alertText({ kind: 'CalibrationDue', params: { pump: '2', nozzle: '1', failed: '1' } }).key).toBe('alert.calFailed');
  });
});

describe('daily report', () => {
  const day = (d: string, sales: number, sold: number): DailyRow => ({
    day: d, shiftOpen: false, litres: sold, sales, card: sales, cash: 0, cashVariance: 0, expenses: 5, supplierPayments: 0, other: 0,
    safeOpening: 0, safeClosing: -5, bankOpening: 0, bankClosing: sales, fuels: [{ fuelProductId: 'a', opening: 100, received: 0, sold, adjusted: 0, closing: 100 - sold }],
  });
  const report: DailyReport = {
    from: '2026-12-01', to: '2026-12-02', fuels: [{ id: 'a', code: 'GASOLINE_91', name: '91', nameAr: null, colorHex: '#2E7D32' }],
    days: [day('2026-12-01', 20, 10), day('2026-12-02', 40, 20)],
  };
  it('adds the days up', () => {
    expect(dailyTotals(report.days)).toEqual({ litres: 30, sales: 60, card: 60, cash: 0, expenses: 10, sold: { a: 30 } });
  });
  it('exports one line per day with stock columns per fuel', () => {
    const lines = dailyCsv(report).trim().split('\r\n');
    expect(lines).toHaveLength(3);
    expect(lines[0]).toContain('gasoline_91_opening');
    expect(lines[2]).toBe('2026-12-02,20,40,40,0,0,5,0,0,0,-5,0,40,100,0,20,0,80');
  });
});
