import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { ClosingReading, PagedResult, Shift, ShiftListItem } from '../../core/api/models';

/** Shift endpoints: open, readings, drops, close, history. */
@Injectable({ providedIn: 'root' })
export class ShiftApi {
  private readonly api = inject(ApiService);

  /** The open shift for a branch, or null when none is open (API answers 204). */
  current(branchId: string): Observable<Shift | null> {
    return this.api.get<Shift | null>('/api/shifts/current', { branchId }).pipe(map((s) => s ?? null));
  }
  get(id: string): Observable<Shift> {
    return this.api.get<Shift>(`/api/shifts/${id}`);
  }
  list(branchId: string, page: number, from?: string, to?: string): Observable<PagedResult<ShiftListItem>> {
    return this.api.get<PagedResult<ShiftListItem>>('/api/shifts', { branchId, page, pageSize: 25, from, to });
  }
  open(branchId: string, openingFloat: number, notes: string | null): Observable<Shift> {
    return this.api.post<Shift>('/api/shifts', { branchId, openingFloat, notes, readings: null });
  }
  saveReadings(id: string, readings: ClosingReading[]): Observable<Shift> {
    return this.api.put<Shift>(`/api/shifts/${id}/readings`, { readings });
  }
  drop(id: string, amount: number, reference: string | null, note: string | null): Observable<Shift> {
    return this.api.post<Shift>(`/api/shifts/${id}/drops`, { amount, reference, note });
  }
  close(id: string, countedCash: number, notes: string | null, readings: ClosingReading[], cardTotal: number | null = null): Observable<Shift> {
    return this.api.post<Shift>(`/api/shifts/${id}/close`, { countedCash, notes, readings, cardTotal });
  }
}
