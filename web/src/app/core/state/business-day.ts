/**
 * The business day a moment belongs to. Times before the cut-off count toward the previous day,
 * e.g. with a 04:00 cut-off, 02:30 on the 9th belongs to the 8th.
 */
export function businessDayOf(now: Date, timeZone: string, cutoffHHmm: string): string {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
  }).formatToParts(now);
  const get = (t: string) => Number(parts.find((p) => p.type === t)?.value ?? 0);
  const [ch, cm] = cutoffHHmm.split(':').map(Number);
  const minutes = get('hour') * 60 + get('minute');
  const day = new Date(Date.UTC(get('year'), get('month') - 1, get('day')));
  if (minutes < ch * 60 + cm) day.setUTCDate(day.getUTCDate() - 1);
  return day.toISOString().slice(0, 10);
}
