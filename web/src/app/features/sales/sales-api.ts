import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { CreateSale, FuelProduct, InvoiceStatus, PagedResult, ReferenceValue, Sale, SaleListItem, SalesSummary } from '../../core/api/models';

export interface SaleFilter {
  branchId: string;
  from: string;
  to: string;
  status: InvoiceStatus | '';
  paymentMethod: string;
  search: string;
  page: number;
}

/** Sales endpoints. Screens call this; they never build URLs themselves. */
@Injectable({ providedIn: 'root' })
export class SalesApi {
  private readonly api = inject(ApiService);

  create(sale: CreateSale): Observable<Sale> {
    return this.api.post<Sale>('/api/sales', sale);
  }
  get(id: string): Observable<Sale> {
    return this.api.get<Sale>(`/api/sales/${id}`);
  }
  list(f: SaleFilter): Observable<PagedResult<SaleListItem>> {
    return this.api.get<PagedResult<SaleListItem>>('/api/sales', {
      branchId: f.branchId, from: f.from, to: f.to, status: f.status, paymentMethod: f.paymentMethod, search: f.search,
      page: f.page, pageSize: 25,
    });
  }
  summary(branchId: string, from?: string, to?: string): Observable<SalesSummary> {
    return this.api.get<SalesSummary>('/api/sales/summary', { branchId, from, to });
  }
  void(id: string, reason: string): Observable<Sale> {
    return this.api.post<Sale>(`/api/sales/${id}/void`, { reason });
  }
  fuels(): Observable<FuelProduct[]> {
    return this.api.get<FuelProduct[]>('/api/fuel-products');
  }
  paymentMethods(): Observable<ReferenceValue[]> {
    return this.api.get<ReferenceValue[]>('/api/reference-data/PAYMENT_METHOD/values');
  }
}
