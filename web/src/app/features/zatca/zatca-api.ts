import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { PagedResult, ZatcaDevice, ZatcaDocument, ZatcaDocumentStatus, ZatcaSetup } from '../../core/api/models';

export interface ZatcaDocumentFilter { branchId: string; status?: ZatcaDocumentStatus; from?: string; to?: string; page?: number }

/**
 * HTTP calls for ZATCA phase 2: onboarding the branch units (admin) and the documents sent to Fatoora.
 * Keys, CSIDs and secrets never reach the browser: the API only returns status.
 */
@Injectable({ providedIn: 'root' })
export class ZatcaApi {
  private readonly api = inject(ApiService);
  private readonly http = inject(HttpClient);

  setup(): Observable<ZatcaSetup> { return this.api.get<ZatcaSetup>('/api/zatca/units'); }
  start(branchId: string): Observable<ZatcaDevice> { return this.api.post<ZatcaDevice>('/api/zatca/units', { branchId }); }
  onboard(id: string, otp: string): Observable<ZatcaDevice> { return this.api.post<ZatcaDevice>(`/api/zatca/units/${id}/onboard`, { otp }); }
  renew(id: string, otp: string): Observable<ZatcaDevice> { return this.api.post<ZatcaDevice>(`/api/zatca/units/${id}/renew`, { otp }); }
  retire(id: string): Observable<ZatcaDevice> { return this.api.post<ZatcaDevice>(`/api/zatca/units/${id}/retire`, {}); }

  documents(q: ZatcaDocumentFilter): Observable<PagedResult<ZatcaDocument>> {
    return this.api.get<PagedResult<ZatcaDocument>>('/api/zatca/documents', { pageSize: 20, ...q });
  }
  retry(id: string): Observable<ZatcaDocument> { return this.api.post<ZatcaDocument>(`/api/zatca/documents/${id}/retry`, {}); }
  /** The signed (or, for standard invoices, cleared) UBL XML as text. */
  xml(id: string): Observable<string> { return this.http.get(this.api.url(`/api/zatca/documents/${id}/xml`), { responseType: 'text' }); }
}
