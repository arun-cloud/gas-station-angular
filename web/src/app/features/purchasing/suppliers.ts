import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Supplier } from '../../core/api/models';
import { FORMAT_PIPES } from '../../core/format/format';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { FieldError } from '../../shared/ui/field-error';
import { nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';
import { PurchasingApi } from './purchasing-api';
import { SheetState } from './sheet-state';

/** Suppliers shared by every branch, with what the branches the user can see owe each one. */
@Component({
  selector: 'app-suppliers',
  imports: [ReactiveFormsModule, RouterLink, TranslatePipe, PageHeader, StateView, Sheet, FieldError, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './suppliers.html',
  styleUrl: './purchasing.scss',
})
export class SuppliersPage {
  private readonly api = inject(PurchasingApi);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);

  protected readonly search = signal('');
  protected readonly suppliers = loadableFor(() => ({ s: this.search() }), (q) => this.api.suppliers({ search: q.s }));
  protected readonly empty = computed(() => this.suppliers.status() === 'ready' && !this.suppliers.value()?.items.length);

  protected readonly editing = signal<Supplier | 'new' | null>(null);
  protected readonly sheet = new SheetState();
  protected readonly form = inject(FormBuilder).nonNullable.group({
    code: ['', [Validators.required, Validators.maxLength(20), Validators.pattern(/^[A-Za-z0-9_-]+$/)]],
    name: ['', [Validators.required, Validators.maxLength(150)]],
    nameAr: ['', Validators.maxLength(150)],
    vatNumber: ['', Validators.pattern(/^3\d{13}3$/)],
    contactName: ['', Validators.maxLength(100)],
    phone: ['', Validators.maxLength(30)],
    email: ['', [Validators.email, Validators.maxLength(150)]],
    address: ['', Validators.maxLength(300)],
    paymentTermsDays: [30, [Validators.required, Validators.min(0), Validators.max(365)]],
    isActive: [true],
  });
  protected readonly sheetTitle = computed(() => {
    const e = this.editing();
    if (e === null) return '';
    return e === 'new' ? this.i18n.t('sup.new') : this.i18n.t('sup.edit', { name: e.name });
  });

  protected onSearch(value: string): void {
    this.search.set(value.trim());
  }

  protected openNew(): void {
    this.form.reset();
    this.sheet.reset();
    this.editing.set('new');
  }

  protected openEdit(s: Supplier): void {
    this.form.reset({
      code: s.code, name: s.name, nameAr: s.nameAr ?? '', vatNumber: s.vatNumber ?? '', contactName: s.contactName ?? '',
      phone: s.phone ?? '', email: s.email ?? '', address: s.address ?? '', paymentTermsDays: s.paymentTermsDays, isActive: s.isActive,
    });
    this.sheet.reset();
    this.editing.set(s);
  }

  protected save(): void {
    const e = this.editing();
    if (e === null || !readyToSubmit(this.form)) return;
    const v = this.form.getRawValue();
    const body = {
      code: v.code.trim(), name: v.name.trim(), nameAr: nullIfEmpty(v.nameAr), vatNumber: nullIfEmpty(v.vatNumber),
      contactName: nullIfEmpty(v.contactName), phone: nullIfEmpty(v.phone), email: nullIfEmpty(v.email), address: nullIfEmpty(v.address),
      paymentTermsDays: Number(v.paymentTermsDays), isActive: v.isActive,
    };
    this.sheet.run(e === 'new' ? this.api.createSupplier(body) : this.api.updateSupplier(e.id, body), () => {
      this.editing.set(null);
      this.toast.show(this.i18n.t(e === 'new' ? 'sup.created' : 'common.saved'));
      this.suppliers.reload();
    });
  }
}
