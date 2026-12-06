import { Routes } from '@angular/router';

export const SALES_QUOTES_ROUTES: Routes = [
  { path: 'sales-quotes/create', loadComponent: () => import('./sales-quotes-page/sales-quotes.page').then(module => module.SalesQuotesPageComponent), data: { page: 'sales-quotes', view: 'create' } },
  { path: 'sales-quotes/:recordId/edit', loadComponent: () => import('./sales-quotes-page/sales-quotes.page').then(module => module.SalesQuotesPageComponent), data: { page: 'sales-quotes', view: 'edit' } },
  { path: 'sales-quotes', loadComponent: () => import('./sales-quotes-page/sales-quotes.page').then(module => module.SalesQuotesPageComponent), data: { page: 'sales-quotes' } },
];
