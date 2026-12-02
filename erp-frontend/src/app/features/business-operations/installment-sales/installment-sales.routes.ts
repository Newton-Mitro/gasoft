import { Routes } from '@angular/router';

export const INSTALLMENT_SALES_ROUTES: Routes = [
  {
    path: 'installment-sales/:recordId',
    loadComponent: () => import('./installment-sales-page/installment-sales.page')
      .then(module => module.InstallmentSalesPageComponent),
    data: { page: 'installment-sales', view: 'show' },
  },
  {
    path: 'installment-sales',
    loadComponent: () => import('./installment-sales-page/installment-sales.page')
      .then(module => module.InstallmentSalesPageComponent),
    data: { page: 'installment-sales' },
  },
];
