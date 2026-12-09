import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { FORMAT_PIPES } from '../../core/format/format';
import { EnumLabelPipe, I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { SessionStore } from '../../core/state/session-store';
import { FieldError } from '../../shared/ui/field-error';
import { readyToSubmit } from '../../shared/ui/form-utils';
import { loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { orderStatusClass, receivedShare } from './order-math';
import { PurchasingApi } from './purchasing-api';
import { SheetState } from './sheet-state';

/** One purchase order: lines filling up as deliveries arrive, the deliveries themselves, and the supplier's invoices. */
@Component({
  selector: 'app-purchase-order',
  imports: [ReactiveFormsModule, RouterLink, TranslatePipe, EnumLabelPipe, PageHeader, StateView, Sheet, FieldError, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './purchase-order.html',
  styleUrl: './purchasing.scss',
})
export class PurchaseOrderPage {
  private readonly api = inject(PurchasingApi);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly statusClass = orderStatusClass;
  protected readonly share = receivedShare;

  readonly id = input.required<string>();
  protected readonly order = loadableFor(() => this.id(), (id) => this.api.order(id));

  protected readonly cancelOpen = signal(false);
  protected readonly sheet = new SheetState();
  protected readonly reason = inject(FormBuilder).nonNullable.group({ reason: ['', [Validators.required, Validators.maxLength(300)]] });

  protected openCancel(): void {
    this.reason.reset();
    this.sheet.reset();
    this.cancelOpen.set(true);
  }

  protected cancel(): void {
    if (!readyToSubmit(this.reason)) return;
    this.sheet.run(this.api.cancelOrder(this.id(), this.reason.getRawValue().reason.trim()), () => {
      this.cancelOpen.set(false);
      this.toast.show(this.i18n.t('po.cancelled'));
      this.order.reload();
    });
  }

  protected complete(): void {
    this.sheet.run(this.api.completeOrder(this.id()), () => {
      this.toast.show(this.i18n.t('po.closedShort'));
      this.order.reload();
    });
  }
}
