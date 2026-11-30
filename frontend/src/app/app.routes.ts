import { Routes } from '@angular/router';
import { adminGuard, authGuard } from './core/auth.guard';
import { Shell } from './layout/shell/shell';
import { AUTH_ROUTES } from './features/auth/auth.routes';
import { DASHBOARD_ROUTES } from './features/dashboard/dashboard.routes';
import { PROFILE_ROUTES } from './features/profile/profile.routes';
import { GENERAL_LEDGER_ROUTES } from './features/general-ledger/general-ledger.routes';
import { BUSINESS_OPERATIONS_ROUTES } from './features/business-operations/business-operations.routes';
import { INVENTORY_ROUTES } from './features/inventory/inventory.routes';
import { SETTINGS_ROUTES } from './features/settings/settings.routes';

export const routes: Routes = [
  ...AUTH_ROUTES,
  {
    path: 'shop/:storeSlug/order/:orderNumber',
    loadComponent: () =>
      import('./features/commerce/commerce-storefront').then(module => module.CommerceStorefront),
  },
  {
    path: 'shop/:storeSlug',
    loadComponent: () =>
      import('./features/commerce/commerce-storefront').then(module => module.CommerceStorefront),
  },
  {
    path: '',
    component: Shell,
    canActivate: [authGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      ...DASHBOARD_ROUTES,
      ...PROFILE_ROUTES,
      ...GENERAL_LEDGER_ROUTES,
      ...BUSINESS_OPERATIONS_ROUTES,
      ...INVENTORY_ROUTES,
      ...SETTINGS_ROUTES,
      {
        path: 'commerce',
        canActivate: [adminGuard],
        children: [
          { path: '', pathMatch: 'full', redirectTo: 'overview' },
          { path: 'products', pathMatch: 'full', redirectTo: '/inventory/items' },
          {
            path: ':view',
            loadComponent: () =>
              import('./features/commerce/commerce-dashboard').then(module => module.CommerceDashboard),
          },
        ],
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
