import { Injectable, Pipe, PipeTransform, inject } from '@angular/core';
import { I18nService } from '../i18n/i18n.service';
import { SessionStore } from '../state/session-store';

/**
 * Number and date formatting driven by company settings.
 * Digits stay Latin in both languages (matches the sign typeface and what staff type on keypads).
 */
/** Arabic dates come with direction marks; the cells already set dir="ltr", and the marks reorder the parts. */
const BIDI_MARKS = /[\u200e\u200f\u061c]/g;

@Injectable({ providedIn: 'root' })
export class Formatter {
  private readonly i18n = inject(I18nService);
  private readonly session = inject(SessionStore);

  private locale(): string {
    return this.i18n.lang() === 'ar' ? 'ar-SA-u-nu-latn' : 'en-GB';
  }

  number(value: number | null | undefined, decimals: number): string {
    if (value === null || value === undefined) return '—';
    return new Intl.NumberFormat(this.locale(), { minimumFractionDigits: decimals, maximumFractionDigits: decimals }).format(value);
  }

  litres(value: number | null | undefined, decimals?: number): string {
    return this.number(value, decimals ?? this.session.settings()?.volumeDecimals ?? 3);
  }

  money(value: number | null | undefined, decimals?: number): string {
    return this.number(value, decimals ?? this.session.settings()?.moneyDecimals ?? 2);
  }

  /** Date and time in the company time zone. */
  dateTime(iso: string | null | undefined): string {
    if (!iso) return '—';
    return new Intl.DateTimeFormat(this.locale(), {
      timeZone: this.session.settings()?.timeZone ?? 'Asia/Riyadh',
      year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
    }).format(new Date(iso)).replace(BIDI_MARKS, '');
  }

  /** A date-only value ("2026-12-08") shown without time-zone shifts. */
  date(isoDate: string | null | undefined): string {
    if (!isoDate) return '—';
    const d = isoDate.length > 10 ? new Date(isoDate) : new Date(`${isoDate}T00:00:00Z`);
    return new Intl.DateTimeFormat(this.locale(), {
      timeZone: isoDate.length > 10 ? (this.session.settings()?.timeZone ?? 'Asia/Riyadh') : 'UTC',
      year: 'numeric', month: '2-digit', day: '2-digit',
    }).format(d).replace(BIDI_MARKS, '');
  }
}

@Pipe({ name: 'litres', pure: false })
export class LitresPipe implements PipeTransform {
  private readonly f = inject(Formatter);
  transform(v: number | null | undefined, decimals?: number): string { return this.f.litres(v, decimals); }
}

@Pipe({ name: 'money', pure: false })
export class MoneyPipe implements PipeTransform {
  private readonly f = inject(Formatter);
  transform(v: number | null | undefined, decimals?: number): string { return this.f.money(v, decimals); }
}

@Pipe({ name: 'dt', pure: false })
export class DateTimePipe implements PipeTransform {
  private readonly f = inject(Formatter);
  transform(v: string | null | undefined): string { return this.f.dateTime(v); }
}

@Pipe({ name: 'd', pure: false })
export class DatePipe implements PipeTransform {
  private readonly f = inject(Formatter);
  transform(v: string | null | undefined): string { return this.f.date(v); }
}

export const FORMAT_PIPES = [LitresPipe, MoneyPipe, DateTimePipe, DatePipe] as const;
