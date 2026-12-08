/**
 * Preview of what the server will charge, so the pump readout updates as the cashier types.
 * Mirrors GasStation.Application.Common.Vat; the server result is always the one stored.
 */
export interface SalePreview {
  litres: number;
  total: number;
  vat: number;
}

const round = (v: number, d: number): number => {
  const f = 10 ** d;
  return Math.sign(v) * Math.round(Math.abs(v) * f + Number.EPSILON) / f;
};

export function previewSale(
  mode: 'amount' | 'litres', value: number, pricePerLitre: number, vatRatePercent: number, priceIncludesVat: boolean,
): SalePreview | null {
  if (!(value > 0) || !(pricePerLitre > 0)) return null;
  const r = vatRatePercent / 100;
  if (mode === 'amount') {
    const total = round(value, 2);
    const litres = round(priceIncludesVat ? value / pricePerLitre : value / (pricePerLitre * (1 + r)), 3);
    return { litres, total, vat: round(total - round(total / (1 + r), 2), 2) };
  }
  const litres = round(value, 3);
  if (priceIncludesVat) {
    const total = round(litres * pricePerLitre, 2);
    return { litres, total, vat: round(total - round(total / (1 + r), 2), 2) };
  }
  const net = round(litres * pricePerLitre, 2);
  const vat = round(net * r, 2);
  return { litres, total: round(net + vat, 2), vat };
}
