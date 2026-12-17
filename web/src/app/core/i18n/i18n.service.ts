import { DOCUMENT } from '@angular/common';
import { Injectable, Pipe, PipeTransform, computed, effect, inject, signal } from '@angular/core';
import { ar } from './ar';
import { Dictionary, TranslationKey, en } from './en';

export type Lang = 'ar' | 'en';
const STORAGE_KEY = 'gs.lang';
const dictionaries: Record<Lang, Dictionary> = { en, ar };

/** Runtime language switching with right-to-left support. */
@Injectable({ providedIn: 'root' })
export class I18nService {
  private readonly doc = inject(DOCUMENT);
  readonly lang = signal<Lang>(readStoredLang() ?? 'ar');
  readonly dir = computed(() => (this.lang() === 'ar' ? 'rtl' : 'ltr'));
  private readonly dict = computed(() => dictionaries[this.lang()]);

  constructor() {
    effect(() => {
      const html = this.doc.documentElement;
      html.lang = this.lang();
      html.dir = this.dir();
    });
  }

  /** Sets the language unless the user already chose one on this device. */
  applyDefault(lang: Lang): void {
    if (!readStoredLang()) this.lang.set(lang);
  }

  toggle(): void {
    const next: Lang = this.lang() === 'ar' ? 'en' : 'ar';
    localStorage.setItem(STORAGE_KEY, next);
    this.lang.set(next);
  }

  t(key: TranslationKey, params?: Record<string, string | number>): string {
    let text: string = this.dict()[key] ?? key;
    for (const [name, value] of Object.entries(params ?? {})) text = text.replace(`{${name}}`, String(value));
    return text;
  }

  /** A phrase in a fixed language, for documents that must be bilingual (tax invoices). */
  tIn(lang: Lang, key: TranslationKey): string {
    return dictionaries[lang][key] ?? key;
  }

  /** Picks the Arabic name when the UI is Arabic and one exists. */
  localName(item: { name: string; nameAr: string | null }): string {
    return this.lang() === 'ar' && item.nameAr ? item.nameAr : item.name;
  }
}

function readStoredLang(): Lang | null {
  const v = localStorage.getItem(STORAGE_KEY);
  return v === 'ar' || v === 'en' ? v : null;
}

@Pipe({ name: 't', pure: false })
export class TranslatePipe implements PipeTransform {
  private readonly i18n = inject(I18nService);
  transform(key: TranslationKey, params?: Record<string, string | number>): string {
    return this.i18n.t(key, params);
  }
}

/** Translates enum values from the API, e.g. role "Admin" -> "role.Admin". */
@Pipe({ name: 'enumLabel', pure: false })
export class EnumLabelPipe implements PipeTransform {
  private readonly i18n = inject(I18nService);
  transform(value: string | null | undefined, prefix: 'role' | 'status' | 'pumpStatus' | 'calResult' | 'calState' | 'invoiceKind' | 'invoiceStatus' | 'shiftStatus' | 'cashKind' | 'severity' | 'faultStatus' | 'poStatus' | 'apStatus' | 'paidFrom' | 'bankKind' | 'transferStatus' | 'transferKind'): string {
    if (!value) return '';
    const key = `${prefix}.${value}`;
    return key in en ? this.i18n.t(key as TranslationKey) : value;
  }
}

/** Form of a counted phrase: Arabic needs one, few (2 to 10) and many; English uses one and the plural for the rest. */
export function countForm(n: number): 'one' | 'few' | 'many' {
  return n === 1 ? 'one' : n >= 2 && n <= 10 ? 'few' : 'many';
}
