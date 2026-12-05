import { TestBed } from '@angular/core/testing';
import { HotToastService } from '@ngxpert/hot-toast';
import { of } from 'rxjs';
import { AuthService } from '../../core/auth.service';
import { CommerceApiService, CommerceOrder, Company } from './commerce-api.service';
import { NotificationService } from '../../shared/services/notification.service';
import { CommerceOrders } from './commerce-orders';

describe('CommerceOrders fulfillment', () => {
  let requestedOrderPage: [number, number, number] | null;
  let notifications: { confirm: ReturnType<typeof vi.fn> };

  beforeEach(() => {
    requestedOrderPage = null;
    notifications = { confirm: vi.fn().mockResolvedValue(false) };
    TestBed.configureTestingModule({
      imports: [CommerceOrders],
      providers: [
        { provide: AuthService, useValue: {} },
        { provide: NotificationService, useValue: notifications },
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

  it('uses the SweetAlert confirmation before changing an order status', async () => {
    const component = TestBed.createComponent(CommerceOrders).componentInstance;
    component.company = {
      id: 42,
      code: 'ACME',
      legalName: 'Acme',
      functionalCurrencyCode: 'USD',
    } satisfies Company;
    const order = {
      id: 7,
      orderNumber: 'ORD-7',
      status: 'Confirmed',
      paymentMethod: 'Stripe',
      paymentStatus: 'Paid',
      currencyCode: 'USD',
      grandTotal: 100,
      lines: [],
    } satisfies CommerceOrder;

    await component.advanceOrder(order);

    expect(notifications.confirm).toHaveBeenCalledWith(expect.objectContaining({
      title: 'Start processing this order?',
      confirmButtonText: 'Start processing',
    }));
    expect(component.saving).toBe(false);
  });
});
