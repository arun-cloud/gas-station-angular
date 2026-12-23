import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { BranchAutomation, FuelOrderPlan, SaveBranchAutomation } from '../../core/api/models';

/** Fuel order advice, and the settings of what a branch does by itself. */
@Injectable({ providedIn: 'root' })
export class AutomationApi {
  private readonly api = inject(ApiService);

  orders(branchId: string): Observable<FuelOrderPlan> { return this.api.get<FuelOrderPlan>('/api/stock/orders', { branchId }); }
  settings(branchId: string): Observable<BranchAutomation> { return this.api.get<BranchAutomation>('/api/automation', { branchId }); }
  save(body: SaveBranchAutomation): Observable<BranchAutomation> { return this.api.put<BranchAutomation>('/api/automation', body); }
  sendTest(branchId: string): Observable<void> { return this.api.post<void>(`/api/automation/test-email?branchId=${branchId}`, {}); }
}
