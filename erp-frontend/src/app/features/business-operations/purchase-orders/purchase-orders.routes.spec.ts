import { PURCHASE_ORDERS_ROUTES } from './purchase-orders.routes';

describe('purchase order routes', () => {
  it('loads distinct index, create, and edit pages', async () => {
    const [createRoute, editRoute, indexRoute] = PURCHASE_ORDERS_ROUTES;
    const pages = await Promise.all([
      createRoute.loadComponent!(),
      editRoute.loadComponent!(),
      indexRoute.loadComponent!(),
    ]);

    expect([createRoute.path, editRoute.path, indexRoute.path]).toEqual([
      'purchase-orders/create',
      'purchase-orders/:recordId/edit',
      'purchase-orders',
    ]);
    expect(new Set(pages).size).toBe(3);
  });
});
