import { routes } from './pos-app.routes';
import { posSessionGuard } from './core/pos-session.guard';
import { posAdminGuard } from './core/pos-admin.guard';
import { PosLoginPage } from './features/login/pos-login.page';
import { CounterPage } from './features/counter/counter.page';
import { CustomersPage } from './features/customers/customers.page';
import { SalesInvoicesPage } from './features/sales-invoices/sales-invoices.page';
import { StoreOrdersPage } from './features/store-orders/store-orders.page';

describe('standalone POS routes', () => {
  it('uses its own cashier sign-in and guarded counter page', () => {
    expect(routes[0]).toEqual({ path: 'login', component: PosLoginPage });
    expect(routes[1]).toEqual({ path: '', component: CounterPage, canActivate: [posSessionGuard] });
  });

  it('registers customer, invoice, and admin-only store order workspaces', () => {
    expect(routes).toContainEqual({ path: 'customers', component: CustomersPage, canActivate: [posSessionGuard] });
    expect(routes).toContainEqual({ path: 'sales-invoices', component: SalesInvoicesPage, canActivate: [posSessionGuard] });
    expect(routes.some(route => route.path === 'sales-activity')).toBe(false);
    expect(routes).toContainEqual({
      path: 'store-orders',
      component: StoreOrdersPage,
      canActivate: [posSessionGuard, posAdminGuard],
    });
  });
});
