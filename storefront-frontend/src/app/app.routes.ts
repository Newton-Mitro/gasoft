import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    loadComponent: () =>
      import('./features/commerce/commerce-storefront').then(
        module => module.CommerceStorefront,
      ),
  },
  {
    path: 'shop/:storeSlug/order/:orderNumber',
    loadComponent: () =>
      import('./features/commerce/commerce-storefront').then(
        module => module.CommerceStorefront,
      ),
  },
  {
    path: 'shop/:storeSlug/product/:productId',
    loadComponent: () =>
      import('./features/commerce/commerce-storefront').then(
        module => module.CommerceStorefront,
      ),
  },
  {
    path: 'product/:productId',
    loadComponent: () =>
      import('./features/commerce/commerce-storefront').then(
        module => module.CommerceStorefront,
      ),
  },
  {
    path: 'shop/:storeSlug',
    loadComponent: () =>
      import('./features/commerce/commerce-storefront').then(
        module => module.CommerceStorefront,
      ),
  },
  {
    path: '**',
    loadComponent: () => import('./storefront-home').then(module => module.StorefrontHome),
  },
];
