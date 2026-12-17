import { describe, expect, it } from 'vitest';
import { money, owedByOtherBranches, spreadOldestFirst, wholeDays } from './payment-math';

describe('payment math', () => {
  it('pays the oldest bills in full first', () => {
    const parts = spreadOldestFirst([{ id: 'a', balance: 1000 }, { id: 'b', balance: 2000 }, { id: 'c', balance: 4000 }], 4500);
    expect([...parts]).toEqual([['a', 1000], ['b', 2000], ['c', 1500]]);
  });
  it('stops when the money runs out and ignores a negative amount', () => {
    expect([...spreadOldestFirst([{ id: 'a', balance: 10 }, { id: 'b', balance: 10 }], 10)]).toEqual([['a', 10]]);
    expect(spreadOldestFirst([{ id: 'a', balance: 10 }], -5).size).toBe(0);
  });
  it('rounds to halalas', () => {
    expect(money(0.1 + 0.2)).toBe(0.3);
    expect([...spreadOldestFirst([{ id: 'a', balance: 33.335 }], 100)]).toEqual([['a', 33.34]]);
  });
  it('totals what other branches will owe the paying branch', () => {
    const owed = owedByOtherBranches([
      { branchId: 'main', amount: 100 }, { branchId: 'north', amount: 50.1 }, { branchId: 'north', amount: 0.2 }, { branchId: 'east', amount: 0 },
    ], 'main');
    expect([...owed]).toEqual([['north', 50.3]]);
  });
  it('shows whole days, never below zero', () => {
    expect(wholeDays(3.9)).toBe(3);
    expect(wholeDays(-1)).toBe(0);
    expect(wholeDays(null)).toBeNull();
  });
});
