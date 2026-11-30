import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: 'shop/:storeSlug/order/:orderNumber',
    loadComponent: () =>
      import('../../../../src/app/features/commerce/commerce-storefront').then(
        module => module.CommerceStorefront,
      ),
  },
  {
    path: 'shop/:storeSlug',
    loadComponent: () =>
      import('../../../../src/app/features/commerce/commerce-storefront').then(
        module => module.CommerceStorefront,
      ),
  },
  {
    path: '**',
    loadComponent: () => import('./storefront-home').then(module => module.StorefrontHome),
  },
];
