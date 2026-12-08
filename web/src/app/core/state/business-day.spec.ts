import { describe, expect, it } from 'vitest';
import { businessDayOf } from './business-day';

describe('businessDayOf', () => {
  it('uses the calendar date with a midnight cut-off', () => {
    expect(businessDayOf(new Date('2026-12-08T21:30:00Z'), 'Asia/Riyadh', '00:00')).toBe('2026-12-09');
  });
  it('counts early-morning sales toward the previous day', () => {
    // 02:30 Riyadh on the 9th, cut-off 04:00
    expect(businessDayOf(new Date('2026-12-08T23:30:00Z'), 'Asia/Riyadh', '04:00')).toBe('2026-12-08');
  });
  it('moves to the new day after the cut-off', () => {
    // 04:30 Riyadh on the 9th
    expect(businessDayOf(new Date('2026-12-09T01:30:00Z'), 'Asia/Riyadh', '04:00')).toBe('2026-12-09');
  });
});
