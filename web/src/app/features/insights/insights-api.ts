import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import {
  AppNotification, AuditLogEntry, BranchDashboard, BranchOverview, DailyReport, MarginReport, PagedResult, SalesReport, UnreadCount, VatReport, ZatcaCompliance,
} from '../../core/api/models';

export interface AuditFilter {
  from?: string; to?: string; entityType?: string; action?: string; search?: string; branchId?: string; page?: number;
}
export interface ReportRange { branchId: string; from: string; to: string }

/** HTTP calls for the audit log, alerts, reports and dashboards. */
@Injectable({ providedIn: 'root' })
export class InsightsApi {
  private readonly api = inject(ApiService);

  auditLogs(q: AuditFilter): Observable<PagedResult<AuditLogEntry>> {
    return this.api.get<PagedResult<AuditLogEntry>>('/api/audit-logs', { pageSize: 25, ...q });
  }
  auditEntityTypes(): Observable<string[]> { return this.api.get<string[]>('/api/audit-logs/entity-types'); }

  notifications(q: { branchId: string; includeResolved?: boolean; page?: number }): Observable<PagedResult<AppNotification>> {
    return this.api.get<PagedResult<AppNotification>>('/api/notifications', { pageSize: 30, ...q });
  }
  unreadCount(branchId: string): Observable<UnreadCount> { return this.api.get<UnreadCount>('/api/notifications/unread-count', { branchId }); }
  markRead(id: string): Observable<void> { return this.api.post<void>(`/api/notifications/${id}/read`, {}); }
  markAllRead(branchId: string): Observable<void> { return this.api.post<void>(`/api/notifications/read-all?branchId=${branchId}`, {}); }
  scan(branchId: string): Observable<void> { return this.api.post<void>(`/api/notifications/scan?branchId=${branchId}`, {}); }

  dailyReport(q: ReportRange): Observable<DailyReport> { return this.api.get<DailyReport>('/api/reports/daily', { ...q }); }
  summaryPdf(branchId: string, day: string, language: string): Observable<Blob> {
    return this.api.getFile('/api/reports/daily-summary.pdf', { branchId, day, language });
  }
  salesReport(q: ReportRange): Observable<SalesReport> { return this.api.get<SalesReport>('/api/reports/sales', { ...q }); }
  marginReport(q: ReportRange): Observable<MarginReport> { return this.api.get<MarginReport>('/api/reports/margin', { ...q }); }
  vatReport(q: ReportRange): Observable<VatReport> { return this.api.get<VatReport>('/api/reports/vat', { ...q }); }

  dashboard(branchId: string): Observable<BranchDashboard> { return this.api.get<BranchDashboard>('/api/dashboard', { branchId }); }
  zatca(q: ReportRange): Observable<ZatcaCompliance> { return this.api.get<ZatcaCompliance>('/api/zatca/compliance', { ...q }); }

  overview(): Observable<BranchOverview[]> { return this.api.get<BranchOverview[]>('/api/dashboard/overview'); }
}
