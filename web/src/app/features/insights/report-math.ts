import { DailyReport, DailyRow } from '../../core/api/models';

/** Date ranges and CSV export for the reports page. Pure functions, no Angular. */

export type RangePreset = 'thisMonth' | 'lastMonth' | 'last30' | 'thisYear';

/** A preset range ending no later than today (yyyy-mm-dd, the business day). */
export function presetRange(preset: RangePreset, today: string): { from: string; to: string } {
  const [y, m] = today.split('-').map(Number);
  switch (preset) {
    case 'thisMonth': return { from: `${y}-${pad(m)}-01`, to: today };
    case 'lastMonth': {
      const ly = m === 1 ? y - 1 : y;
      const lm = m === 1 ? 12 : m - 1;
      return { from: `${ly}-${pad(lm)}-01`, to: `${ly}-${pad(lm)}-${pad(daysIn(ly, lm))}` };
    }
    case 'last30': return { from: addDays(today, -29), to: today };
    case 'thisYear': return { from: `${y}-01-01`, to: today };
  }
}

export function addDays(day: string, n: number): string {
  const d = new Date(`${day}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + n);
  return d.toISOString().slice(0, 10);
}

/** Inclusive number of days in the range. */
export function rangeDays(from: string, to: string): number {
  return Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86_400_000) + 1;
}

export type CsvCell = string | number | null | undefined;

/** RFC 4180 CSV with a byte-order mark so Excel opens Arabic text correctly. Numbers stay unformatted. */
export function toCsv(header: readonly string[], rows: readonly (readonly CsvCell[])[]): string {
  const line = (cells: readonly CsvCell[]) => cells.map(cell).join(',');
  return '﻿' + [line(header), ...rows.map(line)].join('\r\n') + '\r\n';
}

function cell(v: CsvCell): string {
  if (v === null || v === undefined) return '';
  const s = String(v);
  // A leading = + - @ would run as a formula in a spreadsheet; prefix text (not numbers) with a quote.
  const safe = typeof v === 'string' && /^[=+\-@]/.test(s) ? `'${s}` : s;
  return /[",\r\n]/.test(safe) ? `"${safe.replace(/"/g, '""')}"` : safe;
}

/** Column totals of the daily report. Fuel litres are keyed by fuel id. */
export function dailyTotals(days: readonly DailyRow[]): { litres: number; sales: number; card: number; cash: number; expenses: number; sold: Record<string, number> } {
  const t = { litres: 0, sales: 0, card: 0, cash: 0, expenses: 0, sold: {} as Record<string, number> };
  for (const d of days) {
    t.litres += d.litres; t.sales += d.sales; t.card += d.card; t.cash += d.cash; t.expenses += d.expenses;
    for (const f of d.fuels) t.sold[f.fuelProductId] = (t.sold[f.fuelProductId] ?? 0) + f.sold;
  }
  return t;
}

/** One line per day with every figure of the opened rows. */
export function dailyCsv(r: DailyReport): string {
  const fuelHead = r.fuels.flatMap((f) => ['opening', 'received', 'sold', 'adjusted', 'closing'].map((c) => `${f.code.toLowerCase()}_${c}`));
  const rows = r.days.map((d): CsvCell[] => [
    d.day, d.litres, d.sales, d.card, d.cash, d.cashVariance, d.expenses, d.supplierPayments, d.other, d.safeOpening, d.safeClosing, d.bankOpening, d.bankClosing,
    ...r.fuels.flatMap((f): CsvCell[] => {
      const x = d.fuels.find((y) => y.fuelProductId === f.id);
      return x ? [x.opening, x.received, x.sold, x.adjusted, x.closing] : ['', '', '', '', ''];
    }),
  ]);
  return toCsv(['day', 'litres', 'sales', 'card', 'cash', 'cash_over_short', 'expenses', 'supplier_payments', 'other', 'safe_opening', 'safe_closing',
    'bank_opening', 'bank_closing', ...fuelHead], rows);
}

/** Nice round ticks from zero for a column chart's value axis. */
export function niceTicks(max: number, count = 4): number[] {
  if (max <= 0) return [0];
  const raw = max / count;
  const mag = 10 ** Math.floor(Math.log10(raw));
  const step = [1, 2, 2.5, 5, 10].map((f) => f * mag).find((s) => s >= raw) ?? 10 * mag;
  const ticks: number[] = [];
  for (let v = 0; v < max + step * 0.999; v += step) ticks.push(Math.round(v * 1e6) / 1e6);
  return ticks;
}

function pad(n: number): string { return String(n).padStart(2, '0'); }
function daysIn(y: number, m: number): number { return new Date(Date.UTC(y, m, 0)).getUTCDate(); }
