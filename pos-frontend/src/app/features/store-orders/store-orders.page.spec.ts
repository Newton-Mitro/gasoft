import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { PosApiService, PosStoreOrder } from '../../core/pos-api.service';
import { PosAuthService } from '../../core/pos-auth.service';
import { PosNotificationService } from '../../core/pos-notification.service';
import { StoreOrdersPage } from './store-orders.page';

describe('StoreOrdersPage', () => {
  let updateStoreOrderStatus: ReturnType<typeof vi.fn>;
  let loadStoreOrdersPage: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    updateStoreOrderStatus = vi.fn((companyId: number, _orderId: number, status: string) =>
      of({ ...baseOrder, status }));
    loadStoreOrdersPage = vi.fn(() => of({
      items: [baseOrder],
      page: 1,
      pageSize: 25,
      totalCount: 1,
      totalPages: 1,
    }));
    TestBed.configureTestingModule({
      imports: [StoreOrdersPage],
      providers: [
        { provide: PosApiService, useValue: { updateStoreOrderStatus, loadStoreOrdersPage } },
        { provide: PosAuthService, useValue: { companyId: () => 1, isAdministrator: () => true } },
        { provide: PosNotificationService, useValue: { success: vi.fn() } },
        provideRouter([]),
      ],
    });
  });

  it('only offers manual confirmation for cash-on-delivery orders, then follows fulfillment stages', () => {
    const page = TestBed.createComponent(StoreOrdersPage).componentInstance;
    expect(page.nextAction({ ...baseOrder, paymentMethod: 'CashOnDelivery' })).toEqual({
      label: 'Collect & confirm',
      status: 'Confirmed',
      paymentReceived: true,
    });
    expect(page.nextAction({ ...baseOrder, paymentMethod: 'Card' })).toBeNull();
    expect(page.nextAction({ ...baseOrder, status: 'Confirmed' })?.status).toBe('Processing');
    expect(page.nextAction({ ...baseOrder, status: 'Processing' })?.status).toBe('Packed');
    expect(page.nextAction({ ...baseOrder, status: 'Packed' })?.status).toBe('Shipped');
    expect(page.nextAction({ ...baseOrder, status: 'Shipped' })?.status).toBe('Delivered');
    expect(page.nextAction({ ...baseOrder, status: 'Delivered' })).toBeNull();
  });

  it('labels failed payments as failed rather than complete', () => {
    const page = TestBed.createComponent(StoreOrdersPage).componentInstance;
    const order = { ...baseOrder, status: 'PaymentFailed', paymentStatus: 'Failed' };

    expect(page.displayOrderStatus(order.status)).toBe('Payment failed');
    expect(page.isFailedOrder(order)).toBe(true);
    expect(page.nextAction(order)).toBeNull();
  });

  it('shows order details in a dialog instead of expanding a table row', () => {
    const fixture = TestBed.createComponent(StoreOrdersPage);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.orders-table details')).toBeNull();
    expect(fixture.nativeElement.querySelector('.orders-table tbody tr td:first-child .order-view-button')).toBeNull();
    expect(fixture.nativeElement.querySelector('.orders-table thead th:last-child')?.textContent?.trim()).toBe('View');
    expect(fixture.nativeElement.querySelector('.orders-table tbody tr td:nth-last-child(2) .order-view-button')).toBeNull();

    const viewButton = fixture.nativeElement.querySelector('.orders-table tbody tr td:last-child .order-view-button') as HTMLButtonElement;
    expect(viewButton).not.toBeNull();
    viewButton.click();
    fixture.detectChanges();

    const content = fixture.nativeElement.textContent as string;
    expect(content).toContain('12 Lake Road');
    expect(content).toContain('Office Supplies');
    expect(content).toContain('Size: Large');
    expect(content).toContain('Coupon SAVE10');
    expect(content).toContain('Order total');

    const closeButton = fixture.nativeElement.querySelector('[aria-label="Close order details"]') as HTMLButtonElement;
    closeButton.click();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('[role="dialog"]')).toBeNull();
  });

  it('submits the cash collection confirmation and replaces the order with the server response', () => {
    const page = TestBed.createComponent(StoreOrdersPage).componentInstance;
    const codOrder = { ...baseOrder, paymentMethod: 'CashOnDelivery' };
    page.orders = [codOrder];
    page.updateStatus(codOrder);

    expect(updateStoreOrderStatus).toHaveBeenCalledWith(1, codOrder.id, 'Confirmed', true);
    expect(page.orders[0].status).toBe('Confirmed');
  });
});

const baseOrder: PosStoreOrder = {
  id: 14,
  orderNumber: 'WEB-14',
  status: 'PendingPayment',
  paymentMethod: 'Card',
  paymentStatus: 'Pending',
  customerName: 'Rina Ahmed',
  customerEmail: 'rina@example.test',
  customerPhone: '+880123456789',
  addressLine1: '12 Lake Road',
  addressLine2: null,
  city: 'Dhaka',
  region: null,
  postalCode: null,
  countryCode: 'BD',
  currencyCode: 'BDT',
  subtotal: 100,
  discountTotal: 0,
  shippingTotal: 10,
  taxTotal: 0,
  grandTotal: 110,
  createdAt: '2025-01-01T10:00:00Z',
  fulfilledAt: null,
  salesInvoiceId: null,
  lines: [{
    productId: 5,
    sku: 'OFFICE-5',
    name: 'Office Supplies',
    quantity: 2,
    unitPrice: 50,
    total: 100,
    variantOptions: { Size: 'Large' },
  }],
  deliveryMethod: 'Standard',
  couponCode: 'SAVE10',
};
