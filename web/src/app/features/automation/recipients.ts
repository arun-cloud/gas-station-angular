/** Splits what was typed or pasted (lines, commas, semicolons or spaces) into addresses, without repeats. */
export function parseRecipients(text: string): string[] {
  const seen = new Set<string>();
  return text.split(/[\s,;،؛]+/).filter((a) => {
    const key = a.toLowerCase();
    return !!a && !seen.has(key) && !!seen.add(key);
  });
}

/** A light check while typing; the API has the last word. */
export function recipientsValid(list: readonly string[]): boolean {
  return list.length <= 10 && list.every((a) => /^[^\s@<>"]+@[^\s@<>"]+\.[^\s@<>".]+$/.test(a));
}
