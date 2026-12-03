import { TestBed } from '@angular/core/testing';
import { HotToastService } from '@ngxpert/hot-toast';
import { AuthService } from '../../core/auth.service';
import { CommerceApiService, CommerceOrder, Invoice } from './commerce-api.service';
import { CommerceOverview } from './commerce-overview';

describe('CommerceOverview analytics', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [CommerceOverview],
      providers: [
        { provide: AuthService, useValue: {} },
        { provide: CommerceApiService, useValue: {} },
        { provide: HotToastService, useValue: {} },
      ],
    });
  });

  function createOverview(): CommerceOverview {
    return TestBed.createComponent(CommerceOverview).componentInstance;
  }

  function dateAtMonthOffset(offset: number): string {
    const date = new Date();
    date.setDate(1);
    date.setMonth(date.getMonth() + offset);
    return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-01`;
  }

  function invoice(id: number, invoiceDate: string): Invoice {
    return {
      id,
      partyId: 1,
      invoiceNumber: `INV-${id}`,
      invoiceDate,
      dueDate: invoiceDate,
      currencyCode: 'CAD',
      grandTotal: 100,
      status: 'Posted',
      lines: [],
    };
  }

  it('groups invoices by month and excludes dates outside the six-month chart window', () => {
    const overview = createOverview();
    overview.invoices = [
      invoice(1, dateAtMonthOffset(0)),
      invoice(2, dateAtMonthOffset(0)),
      invoice(3, dateAtMonthOffset(-1)),
      invoice(4, dateAtMonthOffset(-6)),
      invoice(5, 'not-a-date'),
    ];

    expect(overview.invoiceActivity).toHaveLength(6);
    expect(overview.invoiceActivityTotal).toBe(3);
    expect(overview.invoiceActivity.at(-1)?.count).toBe(2);
    expect(overview.invoiceActivity.at(-2)?.count).toBe(1);
  });

  it('groups orders by status and calculates their share of total orders', () => {
    const overview = createOverview();
    const order = (status: string): CommerceOrder => ({
      orderNumber: `ORD-${status}`,
      status,
      paymentMethod: 'CashOnDelivery',
      paymentStatus: 'Pending',
      currencyCode: 'CAD',
      grandTotal: 100,
      lines: [],
    });
    overview.orders = [order('Confirmed'), order('Confirmed'), order('Delivered')];

    expect(overview.orderStatusActivity).toEqual([
      { status: 'Confirmed', label: 'Confirmed', count: 2, share: (2 / 3) * 100 },
      { status: 'Delivered', label: 'Delivered', count: 1, share: (1 / 3) * 100 },
    ]);
  });
});
