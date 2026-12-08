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
          { path: 'lists', loadComponent: () => import('./features/settings/reference-data').then((m) => m.ReferenceDataPage) },
        ],
      },
      { path: 'forbidden', loadComponent: () => import('./shared/ui/not-found').then((m) => m.Forbidden) },
      { path: '**', loadComponent: () => import('./shared/ui/not-found').then((m) => m.NotFound) },
    ],
  },
];
