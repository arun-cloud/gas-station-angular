import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Observable } from 'rxjs';
import { ApiService, toProblem } from '../../core/api/api.service';
import { ReferenceCategory, ReferenceValue } from '../../core/api/models';
import { I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { FieldError } from '../../shared/ui/field-error';
import { ServerErrors, nullIfEmpty, readyToSubmit } from '../../shared/ui/form-utils';
import { loadable } from '../../shared/ui/loadable';
import { Sheet } from '../../shared/ui/sheet';
import { StateView } from '../../shared/ui/state-view';
import { ToastService } from '../../shared/ui/toast';

type Editing =
  | { kind: 'category'; item: ReferenceCategory | null }
  | { kind: 'value'; item: ReferenceValue | null };

const CODE = /^[A-Za-z0-9_]+$/;

@Component({
  selector: 'app-reference-data',
  imports: [ReactiveFormsModule, TranslatePipe, StateView, Sheet, FieldError],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './reference-data.html',
  styleUrl: './reference-data.scss',
})
export class ReferenceDataPage {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);
  protected readonly i18n = inject(I18nService);

  protected readonly categories = loadable(() =>
    this.api.get<ReferenceCategory[]>('/api/reference-data', { includeInactive: true }),
  );
  protected readonly selectedId = signal<string | null>(null);
  protected readonly selected = computed(() => {
    const list = this.categories.value() ?? [];
    return list.find((c) => c.id === this.selectedId()) ?? list[0] ?? null;
  });

  protected readonly editing = signal<Editing | null>(null);
  protected readonly busy = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<ServerErrors>({});

  protected readonly form = inject(FormBuilder).nonNullable.group({
    code: ['', [Validators.required, Validators.maxLength(50), Validators.pattern(CODE)]],
    name: ['', [Validators.required, Validators.maxLength(150)]],
    nameAr: ['', Validators.maxLength(150)],
    description: ['', Validators.maxLength(500)],
    sortOrder: [0, [Validators.min(0), Validators.max(10000)]],
  });

  protected readonly sheetTitle = computed(() => {
    const e = this.editing();
    if (!e) return '';
    if (e.item) return this.i18n.t('branches.editTitle', { name: e.item.name });
    return this.i18n.t(e.kind === 'category' ? 'reference.addCategory' : 'reference.addValue');
  });

  protected edit(target: Editing): void {
    const item = target.item;
    this.form.reset({
      code: item?.code ?? '',
      name: item?.name ?? '',
      nameAr: item?.nameAr ?? '',
      description: target.kind === 'category' ? (target.item?.description ?? '') : '',
      sortOrder: target.kind === 'value' ? (target.item?.sortOrder ?? this.nextSortOrder()) : 0,
    });
    // System list codes are referenced by the app and cannot change.
    if (target.kind === 'category' && target.item?.isSystem) this.form.controls.code.disable();
    else this.form.controls.code.enable();
    this.formError.set(null);
    this.serverErrors.set({});
    this.editing.set(target);
  }

  protected save(): void {
    const e = this.editing();
    const cat = this.selected();
    if (!e || !readyToSubmit(this.form)) return;
    const v = this.form.getRawValue();
    this.busy.set(true);

    let req: Observable<{ id: string }>;
    if (e.kind === 'category') {
      const body = { code: v.code, name: v.name, nameAr: nullIfEmpty(v.nameAr), description: nullIfEmpty(v.description) };
      req = e.item
        ? this.api.put<ReferenceCategory>(`/api/reference-data/categories/${e.item.id}`, body)
        : this.api.post<ReferenceCategory>('/api/reference-data/categories', body);
    } else {
      const body = { code: v.code, name: v.name, nameAr: nullIfEmpty(v.nameAr), sortOrder: v.sortOrder };
      req = e.item
        ? this.api.put<ReferenceValue>(`/api/reference-data/values/${e.item.id}`, body)
        : this.api.post<ReferenceValue>(`/api/reference-data/categories/${cat!.id}/values`, body);
    }

    req.subscribe({
      next: (saved) => {
        this.busy.set(false);
        this.editing.set(null);
        this.toast.show(this.i18n.t('common.saved'));
        if (e.kind === 'category') this.selectedId.set(saved.id);
        this.categories.reload();
      },
      error: (err: unknown) => {
        const p = toProblem(err);
        this.serverErrors.set(p.errors ?? {});
        this.formError.set(p.title);
        this.busy.set(false);
      },
    });
  }

  protected toggleValue(v: ReferenceValue): void {
    this.api.put<ReferenceValue>(`/api/reference-data/values/${v.id}/active`, { isActive: !v.isActive }).subscribe({
      next: () => this.categories.reload(),
      error: (err: unknown) => this.toast.show(toProblem(err).title),
    });
  }

  protected toggleCategory(c: ReferenceCategory): void {
    this.api.put<ReferenceCategory>(`/api/reference-data/categories/${c.id}/active`, { isActive: !c.isActive }).subscribe({
      next: () => this.categories.reload(),
      error: (err: unknown) => this.toast.show(toProblem(err).title),
    });
  }

  private nextSortOrder(): number {
    const values = this.selected()?.values ?? [];
    return values.length ? Math.max(...values.map((v) => v.sortOrder)) + 10 : 10;
  }
}
