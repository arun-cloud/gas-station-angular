import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FORMAT_PIPES } from '../../core/format/format';
import { EnumLabelPipe, I18nService, TranslatePipe } from '../../core/i18n/i18n.service';
import { BranchRequired } from '../../core/state/branch-required';
import { SessionStore } from '../../core/state/session-store';
import { loadableFor } from '../../shared/ui/loadable';
import { PageHeader } from '../../shared/ui/page-header';
import { StateView } from '../../shared/ui/state-view';
import { ShiftApi } from './shift-api';
import { ShiftReport } from './shift-report';

@Component({
  selector: 'app-shift-history',
  imports: [RouterLink, TranslatePipe, EnumLabelPipe, PageHeader, StateView, BranchRequired, ...FORMAT_PIPES],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (session.branch(); as branch) {
      <app-page-header [title]="'shift.history' | t" [subtitle]="i18n.localName(branch)">
        <a class="btn btn--quiet" routerLink="/shift">{{ 'shift.title' | t }}</a>
      </app-page-header>
      <app-state-view [status]="list.status()" [error]="list.error()" [empty]="empty()" [emptyText]="'shift.noHistory' | t" (retry)="list.reload()">
        <div class="table-wrap">
          <table class="data">
            <thead>
              <tr>
                <th scope="col">{{ 'shift.businessDay' | t }}</th>
                <th scope="col">{{ 'shift.number' | t }}</th>
                <th scope="col">{{ 'shift.openedAt' | t }}</th>
                <th scope="col">{{ 'shift.closedAt' | t }}</th>
                <th scope="col">{{ 'sales.cashier' | t }}</th>
                <th scope="col" class="end">{{ 'shift.variance' | t }}</th>
                <th scope="col">{{ 'users.status' | t }}</th>
              </tr>
            </thead>
            <tbody>
              @for (s of list.value()?.items; track s.id) {
                <tr>
                  <td><a class="num" [routerLink]="['/shifts', s.id]">{{ s.businessDay | d }}</a></td>
                  <td class="num">{{ s.number }}</td>
                  <td class="num">{{ s.openedAt | dt }}</td>
                  <td class="num">{{ s.closedAt | dt }}</td>
                  <td>{{ s.openedBy }}</td>
                  <td class="end num" dir="ltr" [class.short]="(s.cashVariance ?? 0) < 0">{{ s.cashVariance !== null ? (s.cashVariance | money) : '—' }}</td>
                  <td><span class="status" [class.status--go]="s.status === 'Closed'" [class.status--wait]="s.status === 'Open'">{{ s.status | enumLabel: 'shiftStatus' }}</span></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        @if ((list.value()?.totalPages ?? 0) > 1) {
          <nav class="pager" [attr.aria-label]="'common.pagination' | t">
            <button type="button" class="btn btn--quiet btn--small" [disabled]="page() <= 1" (click)="page.set(page() - 1)">{{ 'common.previous' | t }}</button>
            <span>{{ 'common.pageOf' | t: { page: page(), total: list.value()!.totalPages } }}</span>
            <button type="button" class="btn btn--quiet btn--small" [disabled]="page() >= list.value()!.totalPages" (click)="page.set(page() + 1)">{{ 'common.next' | t }}</button>
          </nav>
        }
      </app-state-view>
    } @else {
      <app-branch-required />
    }
  `,
  styles: `.short { color: var(--halt); } .pager { display: flex; align-items: center; justify-content: end; gap: var(--s-3); margin-block-start: var(--s-4); }`,
})
export class ShiftHistory {
  private readonly shifts = inject(ShiftApi);
  protected readonly i18n = inject(I18nService);
  protected readonly session = inject(SessionStore);
  protected readonly page = signal(1);
  protected readonly list = loadableFor(
    () => (this.session.branch() ? { b: this.session.branch()!.id, p: this.page() } : null),
    (k) => this.shifts.list(k.b, k.p),
  );
  protected readonly empty = computed(() => this.list.status() === 'ready' && !this.list.value()?.items.length);
}

@Component({
  selector: 'app-shift-detail',
  imports: [RouterLink, TranslatePipe, PageHeader, StateView, ShiftReport],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header [title]="'shift.reportTitle' | t" [subtitle]="shift.value() ? ('shift.closedTitle' | t: { n: shift.value()!.number }) : ''">
      <a class="btn btn--quiet" routerLink="/shifts">{{ 'common.back' | t }}</a>
    </app-page-header>
    <app-state-view [status]="shift.status()" [error]="shift.error()" (retry)="shift.reload()">
      @if (shift.value(); as s) { <app-shift-report [shift]="s" /> }
    </app-state-view>
  `,
})
export class ShiftDetail {
  readonly id = input.required<string>();
  private readonly shifts = inject(ShiftApi);
  protected readonly shift = loadableFor(() => this.id(), (id) => this.shifts.get(id));
}
