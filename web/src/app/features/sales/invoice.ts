import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { toProblem } from '../../core/api/api.service';
import { Sale, ZatcaDocumentStatus } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { FORMAT_PIPES } from '../../core/format/format';
import { TranslationKey } from '../../core/i18n/en';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { readyToSubmit } from '../../shared/ui/form-utils';
import { loadable, loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { QrCode } from '../../shared/ui/qr-code';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { Bilingual } from './bilingual';
import { SalesApi } from './sales-api';
import { zatcaDocStatusClass, zatcaDocStatusKey } from '../zatca/zatca-text';

/** One sale as a printable, bilingual tax invoice (simplified for walk-in customers, standard for businesses). */
@Component({
  selector: 'app-invoice',
  imports: [ReactiveFormsModule, RouterLink, TranslatePipe, PageHeader, StateView, Sheet, FieldError, QrCode, Bilingual, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './invoice.html',
  styleUrl: './invoice.scss',
})
export class Invoice {
  readonly id = input.required<string>();
  private readonly sales = inject(SalesApi);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly auth = inject(AuthService);

  protected readonly sale = loadableFor(() => this.id(), (id) => this.sales.get(id));
  protected readonly methods = loadable(() => this.sales.paymentMethods());
  protected readonly voiding = signal(false);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly form = inject(FormBuilder).nonNullable.group({ reason: ['', [Validators.required, Validators.maxLength(300)]] });

  protected readonly title = computed<TranslationKey>(() =>
    this.sale.value()?.kind === 'Standard' ? 'receipt.taxInvoice' : 'receipt.simplified');

  /** Phase 2 QR when the sale was signed (ZATCA's own once a tax invoice is cleared), else the phase 1 QR. */
  protected printedQr(s: Sale): string | null {
    if (!s.eInvoice) return s.qrCode;
    return s.eInvoice.qrCode;
  }
  protected eStatusKey(st: ZatcaDocumentStatus): TranslationKey { return zatcaDocStatusKey(st); }
  protected eStatusClass(st: ZatcaDocumentStatus): string { return zatcaDocStatusClass(st); }

  protected methodLabel(code: string): string {
    const m = this.methods.value()?.find((x) => x.code === code);
    return m ? (m.nameAr ? `${m.nameAr} | ${m.name}` : m.name) : code;
  }

  /** Fixed "2026-12-09 14:05" in the company time zone, the same on every printed copy whatever the UI language. */
  protected printedTime(iso: string): string {
    const parts = new Intl.DateTimeFormat('en-CA', {
      timeZone: this.session.settings()?.timeZone ?? 'Asia/Riyadh',
      year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
    }).formatToParts(new Date(iso));
    const get = (t: Intl.DateTimeFormatPartTypes) => parts.find((p) => p.type === t)?.value ?? '';
    return `${get('year')}-${get('month')}-${get('day')} ${get('hour')}:${get('minute')}`;
  }

  protected print(): void {
    window.print();
  }

  protected openVoid(): void {
    this.form.reset();
    this.formError.set(null);
    this.voiding.set(true);
  }

  protected confirmVoid(s: Sale): void {
    if (!readyToSubmit(this.form)) return;
    this.busy.set(true);
    this.sales.void(s.id, this.form.getRawValue().reason.trim()).subscribe({
      next: (updated) => {
        this.busy.set(false);
        this.voiding.set(false);
        this.sale.set(updated);
        this.toast.show(this.i18n.t('sales.voidedToast'));
      },
      error: (e: unknown) => {
        this.busy.set(false);
        this.formError.set(toProblem(e).title);
      },
    });
  }
}
