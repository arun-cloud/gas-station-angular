import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FORMAT_PIPES } from '../../core/format/format';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { SessionStore } from '../../core/state/session-store';
import { loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { PaySupplier } from './pay-supplier';
import { TreasuryApi } from './treasury-api';

/** One supplier across the company: what each branch owes, the open bills and the latest payments with their split. */
@Component({
  selector: 'app-supplier-statement',
  imports: [RouterLink, TranslatePipe, PageHeader, StateView, PaySupplier, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './supplier-statement.html',
  styleUrls: ['../purchasing/purchasing.scss', './treasury.scss'],
})
export class SupplierStatementPage {
  private readonly api = inject(TreasuryApi);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);

  readonly id = input.required<string>();
  protected readonly statement = loadableFor(() => this.id(), (id) => this.api.statement(id));
  protected readonly paying = signal(false);
  protected readonly payBill = signal<string | null>(null);

  protected pay(billId: string | null): void {
    this.payBill.set(billId);
    this.paying.set(true);
  }

  protected paid(): void {
    this.paying.set(false);
    this.toast.show(this.i18n.t('ap.paid'));
    this.statement.reload();
  }
}
