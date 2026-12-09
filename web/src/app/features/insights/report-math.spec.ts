import { describe, expect, it } from 'vitest';
import { addDays, niceTicks, presetRange, rangeDays, toCsv } from './report-math';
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
