import { Routes } from '@angular/router';
import { authGuard, guestGuard, roleGuard } from './core/auth/guards';

export const routes: Routes = [
  { path: 'login', canActivate: [guestGuard], loadComponent: () => import('./features/auth/login').then((m) => m.Login) },
  { path: 'register', canActivate: [guestGuard], loadComponent: () => import('./features/auth/register').then((m) => m.Register) },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./layout/shell').then((m) => m.Shell),
    children: [
      { path: '', loadComponent: () => import('./features/dashboard/dashboard').then((m) => m.Dashboard) },
      { path: 'sales', loadComponent: () => import('./features/sales/sales-list').then((m) => m.SalesList) },
      { path: 'sales/new', loadComponent: () => import('./features/sales/new-sale').then((m) => m.NewSale) },
      { path: 'sales/:id', loadComponent: () => import('./features/sales/invoice').then((m) => m.Invoice) },
      { path: 'shift', loadComponent: () => import('./features/shift/shift').then((m) => m.ShiftPage) },
      { path: 'shifts', loadComponent: () => import('./features/shift/shift-history').then((m) => m.ShiftHistory) },
      { path: 'shifts/:id', loadComponent: () => import('./features/shift/shift-history').then((m) => m.ShiftDetail) },
      {
        path: 'cash',
        canActivate: [roleGuard('Admin', 'Manager')],
        loadComponent: () => import('./features/cash/cash').then((m) => m.CashOffice),
      },
      { path: 'fuel-order', loadComponent: () => import('./features/automation/fuel-order').then((m) => m.FuelOrderPage) },
      { path: 'stock', loadComponent: () => import('./features/stock/stock').then((m) => m.StockPage) },
      {
        path: 'reconciliation',
        canActivate: [roleGuard('Admin', 'Manager')],
        loadComponent: () => import('./features/reconciliation/reconciliation').then((m) => m.ReconciliationPage),
      },
      {
        path: 'suppliers',
        canActivate: [roleGuard('Admin', 'Manager')],
        loadComponent: () => import('./features/purchasing/suppliers').then((m) => m.SuppliersPage),
      },
      {
        path: 'suppliers/:id',
        canActivate: [roleGuard('Admin', 'Manager')],
        loadComponent: () => import('./features/treasury/supplier-statement').then((m) => m.SupplierStatementPage),
      },
      {
        path: 'bank',
        canActivate: [roleGuard('Admin', 'Manager')],
        loadComponent: () => import('./features/treasury/bank').then((m) => m.BankPage),
      },
      {
        path: 'money',
        canActivate: [roleGuard('Admin', 'Manager')],
        loadComponent: () => import('./features/treasury/money').then((m) => m.MoneyPage),
      },
      {
        path: 'purchases',
        canActivate: [roleGuard('Admin', 'Manager')],
        loadComponent: () => import('./features/purchasing/purchases').then((m) => m.PurchasesPage),
      },
      {
        path: 'purchases/:id',
        canActivate: [roleGuard('Admin', 'Manager')],
        loadComponent: () => import('./features/purchasing/purchase-order').then((m) => m.PurchaseOrderPage),
      },
      {
        path: 'payables',
        canActivate: [roleGuard('Admin', 'Manager')],
        loadComponent: () => import('./features/purchasing/payables').then((m) => m.PayablesPage),
      },
      {
        path: 'expenses',
        canActivate: [roleGuard('Admin', 'Manager')],
        loadComponent: () => import('./features/purchasing/expenses').then((m) => m.ExpensesPage),
      },
      { path: 'notifications', loadComponent: () => import('./features/insights/notifications').then((m) => m.NotificationsPage) },
      {
        path: 'reports',
        canActivate: [roleGuard('Admin', 'Manager')],
        loadComponent: () => import('./features/insights/reports').then((m) => m.ReportsPage),
      },
      {
        path: 'zatca/setup',
        canActivate: [roleGuard('Admin')],
        loadComponent: () => import('./features/zatca/zatca-setup').then((m) => m.ZatcaSetupPage),
      },
      {
        path: 'zatca',
        canActivate: [roleGuard('Admin', 'Manager')],
        loadComponent: () => import('./features/zatca/zatca').then((m) => m.ZatcaPage),
      },
      {
        path: 'audit',
        canActivate: [roleGuard('Admin')],
        loadComponent: () => import('./features/insights/audit').then((m) => m.AuditPage),
      },
      { path: 'maintenance', loadComponent: () => import('./features/maintenance/maintenance').then((m) => m.MaintenancePage) },
      { path: 'station', loadComponent: () => import('./features/station/station').then((m) => m.Station) },
      { path: 'prices', loadComponent: () => import('./features/prices/prices').then((m) => m.Prices) },
      { path: 'calibration', loadComponent: () => import('./features/calibration/calibration').then((m) => m.CalibrationPage) },
      {
        path: 'branches',
        canActivate: [roleGuard('Admin')],
        loadComponent: () => import('./features/branches/branches').then((m) => m.Branches),
      },
      {
        path: 'users',
        canActivate: [roleGuard('Admin')],
        loadComponent: () => import('./features/users/users').then((m) => m.Users),
      },
      {
        path: 'settings',
        canActivate: [roleGuard('Admin', 'Manager')],
        loadComponent: () => import('./features/settings/settings-layout').then((m) => m.SettingsLayout),
        children: [
          { path: '', pathMatch: 'full', redirectTo: 'company' },
          { path: 'company', loadComponent: () => import('./features/settings/company-settings').then((m) => m.CompanySettingsPage) },
          { path: 'general', loadComponent: () => import('./features/settings/general-settings').then((m) => m.GeneralSettingsPage) },
          { path: 'automation', loadComponent: () => import('./features/automation/automation-settings').then((m) => m.AutomationSettingsPage) },
          { path: 'fuels', loadComponent: () => import('./features/settings/fuels').then((m) => m.FuelsPage) },
          { path: 'lists', loadComponent: () => import('./features/settings/reference-data').then((m) => m.ReferenceDataPage) },
        ],
      },
      { path: 'forbidden', loadComponent: () => import('./shared/ui/not-found').then((m) => m.Forbidden) },
      { path: '**', loadComponent: () => import('./shared/ui/not-found').then((m) => m.NotFound) },
    ],
  },
];
