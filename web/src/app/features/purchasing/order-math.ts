import { PurchaseOrderStatus } from '../../core/api/models';

export interface DraftLine { orderedLitres: number | null; unitCost: number | null }

const round2 = (v: number) => Math.round((v + Number.EPSILON) * 100) / 100;

/** Order totals as the API computes them: net rounded to cents, VAT on the rounded net. */
export function orderTotals(lines: readonly DraftLine[], vatRatePercent: number): { net: number; vat: number; total: number } {
  const net = round2(lines.reduce((s, l) => s + (Number(l.orderedLitres) || 0) * (Number(l.unitCost) || 0), 0));
  const vat = round2((net * vatRatePercent) / 100);
  return { net, vat, total: round2(net + vat) };
}

/** Share of the ordered litres received, 0 to 1, for the progress gauge. */
export function receivedShare(ordered: number, received: number): number {
  if (ordered <= 0) return 0;
  return Math.min(1, Math.max(0, received / ordered));
}

/** CSS modifier for a status chip. */
export function orderStatusClass(s: PurchaseOrderStatus): string {
  switch (s) {
    case 'Received': return 'status status--go';
    case 'PartiallyReceived': return 'status status--wait';
    case 'Cancelled': return 'status status--halt';
    default: return 'status';
  }
}

/** VAT for an amount entered before VAT, at the company rate. */
export function vatOn(net: number, ratePercent: number): number {
  return round2(((Number(net) || 0) * ratePercent) / 100);
}
