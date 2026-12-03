import { TestBed } from '@angular/core/testing';
import { HotToastService } from '@ngxpert/hot-toast';
import { of } from 'rxjs';
import { AuthService } from '../../core/auth.service';
import { CommerceApiService, CommerceOrder, Company } from './commerce-api.service';
import { CommerceOrders } from './commerce-orders';

describe('CommerceOrders fulfillment', () => {
  let requestedOrderPage: [number, number, number] | null;

  beforeEach(() => {
    requestedOrderPage = null;
    TestBed.configureTestingModule({
      imports: [CommerceOrders],
      providers: [
        { provide: AuthService, useValue: {} },
        {
          provide: CommerceApiService,
          useValue: {
            getCommerceOrdersPage: (companyId: number, page: number, pageSize: number) => {
              requestedOrderPage = [companyId, page, pageSize];
              return of({ items: [], page, pageSize, totalCount: 51, totalPages: 2 });
            },
          },
        },
        { provide: HotToastService, useValue: {} },
      ],
    });
  });

  it('requires COD payment confirmation before processing and hides blocked online orders', () => {
    const component = TestBed.createComponent(CommerceOrders).componentInstance;
    const codOrder = {
      orderNumber: 'ORD-COD',
      status: 'PendingPayment',
      paymentMethod: 'CashOnDelivery',
      paymentStatus: 'Due',
      currencyCode: 'CAD',
      grandTotal: 100,
      lines: [],
    } satisfies CommerceOrder;

    expect(component.nextOrderStatus(codOrder)).toBe('Confirmed');
    expect(component.nextOrderStatus({ ...codOrder, status: 'Confirmed', paymentStatus: 'Paid' }))
      .toBe('Processing');
    expect(component.nextOrderStatus({ ...codOrder, paymentMethod: 'Stripe' })).toBeNull();
  });

  it('loads the selected orders page and applies pagination totals', () => {
    const component = TestBed.createComponent(CommerceOrders).componentInstance;
    component.company = {
      id: 42,
      code: 'ACME',
      legalName: 'Acme',
      functionalCurrencyCode: 'USD',
    } satisfies Company;

    component.onOrderPageChange({ page: 2, pageSize: 50 });

    expect(requestedOrderPage).toEqual([42, 2, 50]);
    expect(component.orders).toEqual([]);
    expect(component.orderPage).toBe(2);
    expect(component.totalOrderCount).toBe(51);
    expect(component.orderTotalPages).toBe(2);
  });
});
