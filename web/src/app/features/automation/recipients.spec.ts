import { parseRecipients, recipientsValid } from './recipients';

describe('report recipients', () => {
  it('splits lines, commas and spaces, and drops repeats', () => {
    expect(parseRecipients(' a@x.com\nb@x.com, A@x.com;c@x.com ')).toEqual(['a@x.com', 'b@x.com', 'c@x.com']);
    expect(parseRecipients('  \n')).toEqual([]);
  });
  it('spots addresses that cannot work', () => {
    expect(recipientsValid(['a@x.com'])).toBe(true);
    expect(recipientsValid(['a@x'])).toBe(false);
    expect(recipientsValid(['owner'])).toBe(false);
    expect(recipientsValid(Array.from({ length: 11 }, (_, i) => `u${i}@x.com`))).toBe(false);
  });
});
