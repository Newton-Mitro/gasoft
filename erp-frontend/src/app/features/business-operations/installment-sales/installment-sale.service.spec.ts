import { of } from 'rxjs';
import { ApiService } from '../../../core/api.service';
import { InstallmentSaleService } from './installment-sale.service';

describe('InstallmentSaleService', () => {
  const plan = {
    id: 8,
    planNumber: 'INS-8',
    status: 'Active',
    salesInvoiceId: 21,
    invoiceNumber: 'INV-21',
    customerId: 5,
    customerName: 'Customer',
    currencyCode: 'USD',
    principalAmount: 100,
    paidAmount: 20,
    remainingAmount: 80,
    nextDueDate: '2026-12-01',
    overdueAmount: 0,
    cadence: 'Monthly',
    installmentCount: 4,
    revision: 1,
    invoiceDate: '2026-11-01',
    invoiceTotal: 100,
    downPaymentAmount: 20,
    firstDueDate: '2026-11-01',
    installments: [{
      id: 30,
      sequence: 1,
      dueDate: '2026-11-01',
      scheduledAmount: 20,
      paidAmount: 20,
      remainingAmount: 0,
      state: 'Paid',
    }],
  };
  const detailPlan = { ...plan, nextDueDate: undefined, overdueAmount: undefined };

  it('requests server-paged plans with search and status filters', () => {
    const calls: unknown[][] = [];
    const api = {
      get: (endpoint: string, companyScoped: boolean, params?: { toString(): string }) => {
        calls.push(['GET', endpoint, companyScoped, params?.toString()]);
        return of({
          items: [{ ...plan, invoiceDate: undefined, invoiceTotal: undefined, downPaymentAmount: undefined,
            firstDueDate: undefined, installments: undefined }],
          page: 2,
          pageSize: 25,
          totalCount: 26,
          totalPages: 2,
        });
      },
    } as unknown as ApiService;
    const service = new InstallmentSaleService(api);

    service.getPage(2, 25, '  customer  ', 'Active').subscribe(result => {
      expect(result.items[0].planNumber).toBe('INS-8');
      expect(result.totalCount).toBe(26);
    });

    expect(calls).toEqual([[
      'GET',
      'installment-sales/page',
      true,
      'page=2&pageSize=25&search=customer&status=Active',
    ]]);
  });

  it('uses company-scoped create, collection, schedule, and cancellation endpoints', () => {
    const calls: unknown[][] = [];
    const api = {
      post: (endpoint: string, body: unknown, companyScoped: boolean) => {
        calls.push(['POST', endpoint, body, companyScoped]);
        return of(endpoint.endsWith('/collections') ? { plan: detailPlan, payment: {
          id: 90, paymentNumber: 'INS-COLLECT-8', amount: 10, status: 'Posted',
        } } : detailPlan);
      },
      put: (endpoint: string, body: unknown, companyScoped: boolean) => {
        calls.push(['PUT', endpoint, body, companyScoped]);
        return of(plan);
      },
    } as unknown as ApiService;
    const service = new InstallmentSaleService(api);
    const createPayload = {
      salesInvoiceId: 21,
      invoiceRevision: 4,
      downPaymentAmount: 20,
      installmentCount: 4,
      cadence: 'Monthly' as const,
    };
    const collectionPayload = {
      expectedRevision: 1,
      paymentNumber: 'INS-COLLECT-8',
      paymentDate: '2026-11-20',
      paymentMethod: 'Cash',
      journalId: 2,
      accountingPeriodId: 3,
      cashAccountId: 4,
      controlAccountId: 5,
      allocations: [{ installmentId: 30, amount: 10 }],
    };
    const schedulePayload = {
      expectedRevision: 1,
      dueDates: [{ installmentId: 31, dueDate: '2027-01-01' }],
    };

    service.create(createPayload).subscribe();
    service.collect(8, collectionPayload).subscribe();
    service.reschedule(8, schedulePayload).subscribe();
    service.cancel(8, 1).subscribe();

    expect(calls).toEqual([
      ['POST', 'installment-sales', createPayload, true],
      ['POST', 'installment-sales/8/collections', collectionPayload, true],
      ['PUT', 'installment-sales/8/schedule', schedulePayload, true],
      ['POST', 'installment-sales/8/cancel', { expectedRevision: 1 }, true],
    ]);
  });

  it('rejects invalid plan records instead of treating them as successful responses', () => {
    const api = {
      get: () => of({ ...plan, remainingAmount: 'not-an-amount' }),
    } as unknown as ApiService;
    let receivedError: unknown;

    new InstallmentSaleService(api).getById(8).subscribe({
      error: error => receivedError = error,
    });

    expect(receivedError).toBeInstanceOf(Error);
    expect((receivedError as Error).message).toContain('response is invalid');
  });

  it('accepts the detail DTO without list-only due summary fields', () => {
    const api = {
      get: () => of(detailPlan),
    } as unknown as ApiService;

    let receivedPlan: unknown;
    new InstallmentSaleService(api).getById(8).subscribe(plan => receivedPlan = plan);

    expect(receivedPlan).toEqual(detailPlan);
  });
});
