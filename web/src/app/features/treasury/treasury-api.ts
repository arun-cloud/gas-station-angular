import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import {
  BankAccount, BankBook, BankEntry, BankEntryKind, BranchTransfer, BranchTransferStatus, MoneyPosition, PagedResult, SupplierPaymentDetail,
  SupplierStatement, TankOutlook, TransferDestination,
} from '../../core/api/models';

export interface BankAccountInput {
  branchId: string; bankName: string; accountName: string; accountNumber: string | null; openingBalance: number; openingDate: string | null;
}
export interface BankAccountUpdate { bankName: string; accountName: string; accountNumber: string | null; isActive: boolean }
export interface BankEntryInput { kind: BankEntryKind; amount: number; occurredAt: string | null; reference: string | null; note: string | null }
export interface TransferInput {
  fromBranchId: string; toBranchId: string; amount: number; fromBankAccountId: string | null; toBankAccountId: string | null;
  occurredAt: string | null; reference: string | null; note: string | null;
}
export interface SupplierPaymentInput {
  supplierId: string; branchId: string; method: string; bankAccountId: string | null; paidAt: string | null; reference: string | null;
  note: string | null; allocations: { invoiceId: string; amount: number }[];
}

/** Bank book, branch transfers, supplier payments over several bills and the tank outlook. */
@Injectable({ providedIn: 'root' })
export class TreasuryApi {
  private readonly api = inject(ApiService);

  accounts(branchId: string): Observable<BankAccount[]> { return this.api.get<BankAccount[]>('/api/bank-accounts', { branchId }); }
  createAccount(body: BankAccountInput): Observable<BankAccount> { return this.api.post<BankAccount>('/api/bank-accounts', body); }
  updateAccount(id: string, body: BankAccountUpdate): Observable<BankAccount> { return this.api.put<BankAccount>(`/api/bank-accounts/${id}`, body); }
  book(id: string, q: { kind?: BankEntryKind | ''; page?: number }): Observable<BankBook> {
    return this.api.get<BankBook>(`/api/bank-accounts/${id}/entries`, { pageSize: 25, ...q });
  }
  record(id: string, body: BankEntryInput): Observable<BankEntry> { return this.api.post<BankEntry>(`/api/bank-accounts/${id}/entries`, body); }

  position(): Observable<MoneyPosition> { return this.api.get<MoneyPosition>('/api/branch-transfers/position'); }
  destinations(): Observable<TransferDestination[]> { return this.api.get<TransferDestination[]>('/api/branch-transfers/destinations'); }
  transfers(q: { status?: BranchTransferStatus | ''; branchId?: string; page?: number }): Observable<PagedResult<BranchTransfer>> {
    return this.api.get<PagedResult<BranchTransfer>>('/api/branch-transfers', { pageSize: 20, ...q });
  }
  createTransfer(body: TransferInput): Observable<BranchTransfer> { return this.api.post<BranchTransfer>('/api/branch-transfers', body); }
  approve(id: string): Observable<BranchTransfer> { return this.api.post<BranchTransfer>(`/api/branch-transfers/${id}/approve`, {}); }
  reject(id: string, reason: string): Observable<BranchTransfer> { return this.api.post<BranchTransfer>(`/api/branch-transfers/${id}/reject`, { reason }); }
  cancel(id: string): Observable<BranchTransfer> { return this.api.post<BranchTransfer>(`/api/branch-transfers/${id}/cancel`, {}); }

  statement(supplierId: string): Observable<SupplierStatement> { return this.api.get<SupplierStatement>(`/api/suppliers/${supplierId}/statement`); }
  pay(body: SupplierPaymentInput): Observable<SupplierPaymentDetail> { return this.api.post<SupplierPaymentDetail>('/api/supplier-payments', body); }

  outlook(branchId: string): Observable<TankOutlook[]> { return this.api.get<TankOutlook[]>('/api/stock/outlook', { branchId }); }
}
