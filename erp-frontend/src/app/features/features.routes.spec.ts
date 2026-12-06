import { BUSINESS_OPERATIONS_ROUTES } from './business-operations/business-operations.routes';
import { AUTH_ROUTES } from './auth/auth.routes';
import { DASHBOARD_ROUTES } from './dashboard/dashboard.routes';
import { GENERAL_LEDGER_ROUTES } from './general-ledger/general-ledger.routes';
import { FISCAL_YEARS_ROUTES } from './general-ledger/fiscal-years/fiscal-years.routes';
import { INVENTORY_ROUTES } from './inventory/inventory.routes';
import { PROFILE_ROUTES } from './profile/profile.routes';
import { SETTINGS_ROUTES } from './settings/settings.routes';
import { COMMERCE_ROUTES } from './commerce/commerce.routes';
import { REPORTS_ROUTES } from './reports/reports.routes';
import { adminGuard, authGuard } from '../core/auth.guard';
import { routes } from '../app.routes';

describe('feature routes', () => {
  it('keeps storefront pages in the standalone app and protects commerce administration', () => {
    const shellRoute = routes.find(route => route.path === '');
    const commerceRoute = COMMERCE_ROUTES[0];

    expect(routes.some(route => route.path?.startsWith('shop/'))).toBe(false);
    expect(shellRoute?.canActivate).toContain(authGuard);
    expect(commerceRoute?.canActivate).toEqual([adminGuard]);
    expect(commerceRoute?.children?.map(route => route.path)).toEqual([
      '',
      'products',
      'customers',
      'overview',
      'orders',
      'sales',
      'store-settings',
      '**',
    ]);
    expect(commerceRoute?.children?.find(route => route.path === 'products')).toMatchObject({
      path: 'products',
      pathMatch: 'full',
      redirectTo: '/inventory/items',
    });
    expect(commerceRoute?.children?.find(route => route.path === 'customers')).toMatchObject({
      path: 'customers',
      pathMatch: 'full',
      redirectTo: '/customers',
    });
    const storeSettingsRoute = commerceRoute?.children?.find(route => route.path === 'store-settings');
    expect(storeSettingsRoute?.children?.map(route => route.path)).toEqual([
      '',
      'profile',
      'features',
      'payments',
      'delivery',
      'coupons',
      '**',
    ]);
    const pageRoutes = [
      ...(commerceRoute?.children?.filter(route => typeof route.data?.['page'] === 'string') ?? []),
      ...(storeSettingsRoute?.children ?? []),
    ].filter(route => typeof route.data?.['page'] === 'string');
    expect(pageRoutes.map(route => route.data?.['page'])).toEqual([
      'commerce-overview',
      'commerce-orders',
      'commerce-sales',
      'commerce-store-profile',
      'commerce-feature-settings',
      'commerce-payment-settings',
      'commerce-delivery-settings',
      'commerce-coupon-settings',
    ]);
    expect(new Set(pageRoutes.map(route => route.loadComponent)).size).toBe(8);
  });

  it('provides a separate route for first-year starting balances', () => {
    expect(FISCAL_YEARS_ROUTES.find(route =>
      route.path === 'general-ledger/fiscal-years/:recordId/starting-balances')?.data?.['view'])
      .toBe('starting-balances');
  });

  it('provides dedicated routes for create and edit screens', () => {
    const expectedRoutes = [
      ['purchase-orders/create', 'purchase-orders', 'create'],
      ['purchase-orders/:recordId/edit', 'purchase-orders', 'edit'],
      ['sales-quotes/create', 'sales-quotes', 'create'],
      ['sales-quotes/:recordId/edit', 'sales-quotes', 'edit'],
      ['sales-credit-notes/create', 'sales-credit-notes', 'create'],
      ['fixed-assets/create', 'fixed-assets', 'create'],
      ['reports/consolidation/groups/create', 'consolidation', 'create-group'],
      ['reports/consolidation/groups/:groupId/edit', 'consolidation', 'edit-group'],
    ] as const;
    const availableRoutes = [...BUSINESS_OPERATIONS_ROUTES, ...REPORTS_ROUTES];

    for (const [path, page, view] of expectedRoutes) {
      expect(availableRoutes.find(route => route.path === path)).toMatchObject({
        path,
        data: { page, view },
      });
    }
  });

  it('keeps auth, dashboard, and profile routes in their feature definitions', () => {
    expect(AUTH_ROUTES.map((route) => route.path)).toEqual([
      'login',
      'register',
      'forgot-password',
      'reset-password',
    ]);
    expect(DASHBOARD_ROUTES.map((route) => route.path)).toEqual(['dashboard']);
    expect(PROFILE_ROUTES.map((route) => route.path)).toEqual(['account/profile']);
  });

  it('keeps the existing report and resource routes reachable', () => {
    const routes = [
      ...GENERAL_LEDGER_ROUTES,
      ...BUSINESS_OPERATIONS_ROUTES,
      ...INVENTORY_ROUTES,
      ...SETTINGS_ROUTES,
    ];
    const routedPages = new Set(
      routes
        .map((route) => route.data?.['page'])
        .filter((page): page is string => typeof page === 'string'),
    );

    expect(routedPages.has('fiscal-years')).toBe(true);
    expect(routedPages.has('periods')).toBe(true);
    expect(routedPages.has('trial-balance')).toBe(true);
    expect(routedPages.has('income-statement')).toBe(true);
    expect(routedPages.has('balance-sheet')).toBe(true);
    expect(routedPages.has('budget-vs-actual')).toBe(true);
    expect(routedPages.has('fixed-assets')).toBe(true);
    expect(routedPages.has('pos')).toBe(false);
    expect(routedPages.has('pos-register-settings')).toBe(true);
    expect(routedPages.has('notification-settings')).toBe(true);
    expect(routedPages.has('email-configuration')).toBe(true);
    expect(routedPages.has('backup-restore')).toBe(true);
    expect(SETTINGS_ROUTES.find((route) => route.path === 'settings/backup-restore')?.canActivate)
      .toContain(adminGuard);
    expect(SETTINGS_ROUTES.find(route => route.path === 'settings/pos-register')?.canActivate)
      .toContain(adminGuard);
  });

  it('routes resource pages through distinct feature components', () => {
    const routes = [
      ...GENERAL_LEDGER_ROUTES,
      ...BUSINESS_OPERATIONS_ROUTES,
      ...INVENTORY_ROUTES,
      ...SETTINGS_ROUTES,
    ];
    const componentByPage = new Map<string, unknown>();
    for (const route of routes) {
      const page = route.data?.['page'];
      if (typeof page === 'string' && !componentByPage.has(page)) {
        componentByPage.set(page, route.component ?? route.loadComponent);
      }
    }

    expect(componentByPage.get('accounts')).not.toBe(componentByPage.get('account-groups'));
    expect(componentByPage.get('parties')).not.toBe(componentByPage.get('sales-invoices'));
    expect(componentByPage.get('parties')).not.toBe(componentByPage.get('party-addresses'));
    expect(componentByPage.get('party-addresses')).not.toBe(componentByPage.get('parties'));
    expect(componentByPage.get('items')).not.toBe(componentByPage.get('warehouses'));
    expect(componentByPage.get('item-categories')).not.toBe(componentByPage.get('items'));
    expect(componentByPage.get('warehouses')).not.toBe(componentByPage.get('items'));
    expect(componentByPage.get('inventory-balances')).not.toBe(componentByPage.get('warehouses'));
    expect(componentByPage.get('inventory-counts')).not.toBe(
      componentByPage.get('inventory-balances'),
    );
    expect(componentByPage.get('inventory-movements')).not.toBe(
      componentByPage.get('inventory-counts'),
    );
    expect(componentByPage.get('accounts')).toBeDefined();
    expect(componentByPage.get('parties')).toBeDefined();
    expect(componentByPage.get('sales-invoices')).not.toBe(componentByPage.get('parties'));
    expect(componentByPage.get('sales-invoices')).toBeDefined();
    expect(componentByPage.get('journal-entries')).toBeDefined();
    expect(componentByPage.get('journal-entries')).not.toBe(componentByPage.get('journals'));
    expect(componentByPage.get('purchase-bills')).not.toBe(componentByPage.get('sales-invoices'));
    expect(componentByPage.get('purchase-bills')).toBeDefined();
    expect(componentByPage.get('payments')).not.toBe(componentByPage.get('purchase-bills'));
    expect(componentByPage.get('payments')).toBeDefined();
    expect(componentByPage.get('tax-registrations')).not.toBe(componentByPage.get('users'));
    expect(componentByPage.get('tax-registrations')).toBeDefined();
    expect(componentByPage.get('users')).toBeDefined();
    expect(componentByPage.get('company')).toBeDefined();
    expect(componentByPage.get('party-addresses')).toBeDefined();
    expect(componentByPage.get('account-groups')).toBeDefined();
    expect(componentByPage.get('fiscal-years')).toBeDefined();
    expect(componentByPage.get('periods')).toBeDefined();
    expect(componentByPage.get('journals')).toBeDefined();
    expect(componentByPage.get('item-categories')).toBeDefined();
    expect(componentByPage.get('warehouses')).toBeDefined();
    expect(componentByPage.get('inventory-balances')).toBeDefined();
    expect(componentByPage.get('inventory-counts')).toBeDefined();
    expect(componentByPage.get('inventory-movements')).toBeDefined();
    expect(componentByPage.get('trial-balance')).not.toBe(componentByPage.get('income-statement'));
    expect(componentByPage.get('income-statement')).not.toBe(componentByPage.get('balance-sheet'));
    expect(componentByPage.get('budget-vs-actual')).toBeDefined();
    expect(componentByPage.get('fixed-assets')).toBeDefined();
  });
});
