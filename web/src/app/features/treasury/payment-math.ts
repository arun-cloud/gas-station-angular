/** Money rounded to halalas, as the API rounds it. */
export function money(v: number): number {
  return Math.round((v + Number.EPSILON) * 100) / 100;
}

export interface BillShare { id: string; balance: number }

/**
 * Spreads an amount over bills in the order given (oldest due first), paying each in full until the money runs out.
 * Returns the part for each bill that gets something.
 */
export function spreadOldestFirst(bills: readonly BillShare[], amount: number): Map<string, number> {
  const parts = new Map<string, number>();
  let left = money(Math.max(0, amount));
  for (const b of bills) {
    if (left <= 0) break;
    const part = money(Math.min(b.balance, left));
    if (part > 0) parts.set(b.id, part);
    left = money(left - part);
  }
  return parts;
}

/** What each other branch will owe the paying branch after this payment, keyed by branch id. */
export function owedByOtherBranches(
  parts: readonly { branchId: string; amount: number }[], payingBranchId: string,
): Map<string, number> {
  const owed = new Map<string, number>();
  for (const p of parts) {
    if (p.branchId === payingBranchId || p.amount <= 0) continue;
    owed.set(p.branchId, money((owed.get(p.branchId) ?? 0) + p.amount));
  }
  return owed;
}

/** Days left shown as whole days, rounded down, with "today" for under a day. */
export function wholeDays(days: number | null): number | null {
  return days === null ? null : Math.max(0, Math.floor(days));
}
