import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import {
  ExpensePaidFrom, Expenses, Expense, PagedResult, Payables, PurchaseOrder, PurchaseOrderListItem, PurchaseOrderStatus,
  ReferenceValue, Supplier, SupplierInvoice, SupplierInvoiceStatus,
} from '../../core/api/models';

export interface SupplierInput {
  code: string; name: string; nameAr: string | null; vatNumber: string | null; contactName: string | null; phone: string | null;
  email: string | null; address: string | null; paymentTermsDays: number; isActive: boolean;
}
export interface OrderLineInput { fuelProductId: string; orderedLitres: number; unitCost: number }
export interface OrderInput { branchId: string; supplierId: string; expectedOn: string | null; notes: string | null; lines: OrderLineInput[] }
export interface InvoiceInput {
  branchId: string; supplierId: string; purchaseOrderId: string | null; invoiceNumber: string; invoiceDate: string; dueDate: string | null;
  netAmount: number; vatAmount: number; notes: string | null;
}
export interface PaymentInput { amount: number; method: string; paidAt: string | null; reference: string | null; note: string | null }
export interface ExpenseInput {
  branchId: string; categoryCode: string; expenseDate: string | null; description: string; vendor: string | null; total: number;
  vatAmount: number; paidFrom: ExpensePaidFrom; reference: string | null;
}

/** HTTP calls for suppliers, purchase orders, supplier invoices and expenses. */
@Injectable({ providedIn: 'root' })
export class PurchasingApi {
  private readonly api = inject(ApiService);

  suppliers(q: { search?: string; active?: boolean; page?: number; pageSize?: number } = {}): Observable<PagedResult<Supplier>> {
    return this.api.get<PagedResult<Supplier>>('/api/suppliers', { pageSize: 200, ...q });
  }
  createSupplier(body: SupplierInput): Observable<Supplier> { return this.api.post<Supplier>('/api/suppliers', body); }
  updateSupplier(id: string, body: SupplierInput): Observable<Supplier> { return this.api.put<Supplier>(`/api/suppliers/${id}`, body); }

  orders(q: { branchId: string; status?: PurchaseOrderStatus | ''; supplierId?: string; receivable?: boolean; page?: number }): Observable<PagedResult<PurchaseOrderListItem>> {
    return this.api.get<PagedResult<PurchaseOrderListItem>>('/api/purchase-orders', { pageSize: 20, ...q });
  }
  order(id: string): Observable<PurchaseOrder> { return this.api.get<PurchaseOrder>(`/api/purchase-orders/${id}`); }
  createOrder(body: OrderInput): Observable<PurchaseOrder> { return this.api.post<PurchaseOrder>('/api/purchase-orders', body); }
  cancelOrder(id: string, reason: string): Observable<PurchaseOrder> { return this.api.post<PurchaseOrder>(`/api/purchase-orders/${id}/cancel`, { reason }); }
  completeOrder(id: string): Observable<PurchaseOrder> { return this.api.post<PurchaseOrder>(`/api/purchase-orders/${id}/complete`, {}); }

  payables(q: { branchId: string; status?: SupplierInvoiceStatus | ''; overdue?: boolean; open?: boolean; supplierId?: string; page?: number }): Observable<Payables> {
    return this.api.get<Payables>('/api/supplier-invoices', { pageSize: 20, ...q });
  }
  createInvoice(body: InvoiceInput): Observable<SupplierInvoice> { return this.api.post<SupplierInvoice>('/api/supplier-invoices', body); }
  pay(id: string, body: PaymentInput): Observable<SupplierInvoice> { return this.api.post<SupplierInvoice>(`/api/supplier-invoices/${id}/payments`, body); }
  cancelInvoice(id: string, reason: string): Observable<SupplierInvoice> { return this.api.post<SupplierInvoice>(`/api/supplier-invoices/${id}/cancel`, { reason }); }

  expenses(q: { branchId: string; from: string; to: string; categoryCode?: string; page?: number }): Observable<Expenses> {
    return this.api.get<Expenses>('/api/expenses', { pageSize: 25, ...q });
  }
  createExpense(body: ExpenseInput): Observable<Expense> { return this.api.post<Expense>('/api/expenses', body); }
  voidExpense(id: string, reason: string): Observable<Expense> { return this.api.post<Expense>(`/api/expenses/${id}/void`, { reason }); }

  categories(): Observable<ReferenceValue[]> { return this.api.get<ReferenceValue[]>('/api/reference-data/EXPENSE_CATEGORY/values'); }
  paymentMethods(): Observable<ReferenceValue[]> { return this.api.get<ReferenceValue[]>('/api/reference-data/PAYMENT_METHOD/values'); }
}
