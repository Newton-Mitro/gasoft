import { Routes } from '@angular/router';
import { adminGuard } from '../../core/auth.guard';

export const COMMERCE_ROUTES: Routes = [
  {
    path: 'commerce',
    canActivate: [adminGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'overview' },
      { path: 'products', pathMatch: 'full', redirectTo: '/inventory/items' },
      { path: 'customers', pathMatch: 'full', redirectTo: '/customers' },
      {
        path: 'overview',
        data: { page: 'commerce-overview' },
        loadComponent: () => import('./commerce-overview').then(module => module.CommerceOverview),
      },
      {
        path: 'orders',
        data: { page: 'commerce-orders' },
        loadComponent: () => import('./commerce-orders').then(module => module.CommerceOrders),
      },
      {
        path: 'sales',
        data: { page: 'commerce-sales' },
        loadComponent: () => import('./commerce-sales').then(module => module.CommerceSales),
      },
      {
        path: 'store-settings',
        children: [
          { path: '', pathMatch: 'full', redirectTo: 'profile' },
          {
            path: 'profile',
            data: { page: 'commerce-store-profile' },
            loadComponent: () => import('./commerce-store-profile').then(module => module.CommerceStoreProfile),
          },
          {
            path: 'features',
            data: { page: 'commerce-feature-settings' },
            loadComponent: () => import('./commerce-feature-settings').then(module => module.CommerceFeatureSettings),
          },
          {
            path: 'payments',
            data: { page: 'commerce-payment-settings' },
            loadComponent: () => import('./commerce-payment-settings').then(module => module.CommercePaymentSettings),
          },
          {
            path: 'delivery',
            data: { page: 'commerce-delivery-settings' },
            loadComponent: () => import('./commerce-delivery-settings').then(module => module.CommerceDeliverySettings),
          },
          {
            path: 'coupons',
            data: { page: 'commerce-coupon-settings' },
            loadComponent: () => import('./commerce-coupon-settings').then(module => module.CommerceCouponSettings),
          },
          { path: '**', redirectTo: '' },
        ],
      },
      { path: '**', redirectTo: 'overview' },
    ],
  },
];
