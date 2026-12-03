import { Routes } from '@angular/router';
import { posSessionGuard } from './core/pos-session.guard';
import { posAdminGuard } from './core/pos-admin.guard';
import { PosLoginPage } from './features/login/pos-login.page';
import { CounterPage } from './features/counter/counter.page';
import { CustomersPage } from './features/customers/customers.page';
import { SalesInvoicesPage } from './features/sales-invoices/sales-invoices.page';
import { StoreOrdersPage } from './features/store-orders/store-orders.page';

export const routes: Routes = [
  { path: 'login', component: PosLoginPage },
  { path: '', component: CounterPage, canActivate: [posSessionGuard] },
  { path: 'customers', component: CustomersPage, canActivate: [posSessionGuard] },
  { path: 'sales-invoices', component: SalesInvoicesPage, canActivate: [posSessionGuard] },
  { path: 'store-orders', component: StoreOrdersPage, canActivate: [posSessionGuard, posAdminGuard] },
  { path: '**', redirectTo: '' },
];
