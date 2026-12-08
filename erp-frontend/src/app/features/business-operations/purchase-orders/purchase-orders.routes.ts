import { Routes } from '@angular/router';

export const PURCHASE_ORDERS_ROUTES: Routes = [
  { path: 'purchase-orders/create', loadComponent: () => import('./purchase-orders-page/purchase-order-create.page').then(module => module.PurchaseOrderCreatePageComponent), data: { page: 'purchase-orders', view: 'create' } },
  { path: 'purchase-orders/:recordId/edit', loadComponent: () => import('./purchase-orders-page/purchase-order-edit.page').then(module => module.PurchaseOrderEditPageComponent), data: { page: 'purchase-orders', view: 'edit' } },
  { path: 'purchase-orders', loadComponent: () => import('./purchase-orders-page/purchase-orders-index.page').then(module => module.PurchaseOrdersIndexPageComponent), data: { page: 'purchase-orders' } },
];
