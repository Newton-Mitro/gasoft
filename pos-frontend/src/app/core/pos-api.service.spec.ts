import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { PosApiService, PosCustomer, PosSalesInvoiceDetails, PosSettings, UpdatePosCustomerInput } from './pos-api.service';

describe('PosApiService', () => {
  let api: PosApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [PosApiService, provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(PosApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify({ ignoreCancelled: true }));

  it('reports the resource that timed out while loading register data', () => {
    vi.useFakeTimers();
    try {
      let loadError: unknown;
      api.loadItems(1).subscribe({ error: error => loadError = error });

      expect(http.match(() => true)).toHaveLength(1);
      vi.advanceTimersByTime(30_000);

      expect(loadError).toBeInstanceOf(Error);
      if (loadError instanceof Error) {
        expect(loadError.message).toContain('Timed out loading inventory items');
      }
    } finally {
      vi.useRealTimers();
    }
  });

  it('loads saved register settings from the company API', () => {
    const settings: PosSettings = {
      warehouseId: 1,
      journalId: 2,
      accountingPeriodId: 3,
      revenueAccountId: 4,
      shippingRevenueAccountId: 4,
      receivableAccountId: 5,
      settlementAccountId: 6,
      cardSettlementAccountId: 7,
      bankTransferSettlementAccountId: 8,
      mobileWalletSettlementAccountId: 9,
      otherSettlementAccountId: 10,
      taxCodeId: null,
      taxAccountId: null,
      taxAccounts: [],
      inventoryAccountId: 11,
      costOfGoodsSoldAccountId: 12,
      loyaltyLiabilityAccountId: 13,
      loyaltyExpenseAccountId: 14,
      taxCalculationEnabled: true,
      loyaltyEnabled: true,
    };
    let loaded: PosSettings | undefined;

    api.loadSettings(1).subscribe(value => loaded = value);
    http.expectOne({ method: 'GET', url: '/api/v1/companies/1/pos/settings' }).flush(settings);

    expect(loaded).toEqual(settings);
  });

  it('updates a customer and validates the returned party', () => {
    const customer: PosCustomer = {
      id: 8,
      partyNo: 'CUS-8',
      displayName: 'Rina Updated',
      isCustomer: true,
      isSupplier: false,
      email: 'updated@example.test',
      phone: '+880123456789',
      defaultCurrencyCode: 'BDT',
    };
    const input: UpdatePosCustomerInput = {
      partyNo: customer.partyNo,
      displayName: customer.displayName,
      isCustomer: true,
      isSupplier: false,
      email: customer.email ?? null,
      phone: customer.phone ?? null,
      defaultCurrencyCode: customer.defaultCurrencyCode ?? null,
    };
    let updated: PosCustomer | undefined;

    api.updateCustomer(customer.id, input).subscribe(value => updated = value);
    const request = http.expectOne({ method: 'PUT', url: '/api/v1/parties/8' });
    expect(request.request.body).toEqual(input);
    request.flush(customer);

    expect(updated).toEqual(customer);
  });

  it('loads customer pages with available loyalty points for the active company', () => {
    let loaded: unknown;
    api.loadCustomersPage(9, 1, 25, 'Rina').subscribe(value => loaded = value);
    http.expectOne(request =>
      request.method === 'GET' &&
      request.url === '/api/v1/parties/page' &&
      request.params.get('page') === '1' &&
      request.params.get('pageSize') === '25' &&
      request.params.get('isCustomer') === 'true' &&
      request.params.get('search') === 'Rina' &&
      request.params.get('companyId') === '9',
    ).flush({
      items: [{
        id: 8,
        partyNo: 'CUS-8',
        displayName: 'Rina Ahmed',
        isCustomer: true,
        loyaltyPoints: 125,
      }],
      page: 1,
      pageSize: 25,
      totalCount: 1,
      totalPages: 1,
    });

    expect(loaded).toMatchObject({
      items: [{ displayName: 'Rina Ahmed', loyaltyPoints: 125 }],
    });
  });

  it('accepts invoice pages from APIs that do not yet include optional customer identity', () => {
    let loaded: unknown;
    api.loadSalesInvoicesPage(1, 1, 25).subscribe(value => loaded = value);
    http.expectOne(request =>
      request.method === 'GET' &&
      request.url === '/api/v1/companies/1/sales-invoices/page' &&
      request.params.get('page') === '1' &&
      request.params.get('pageSize') === '25',
    ).flush({
      items: [{
        id: 12,
        partyId: 7,
        invoiceNumber: 'INV-12',
        invoiceDate: '2026-12-01',
        dueDate: '2026-12-15',
        currencyCode: 'BDT',
        grandTotal: 125,
        allocatedTotal: 50,
        creditedTotal: 0,
        refundedTotal: 0,
        status: 'Posted',
        lines: [],
      }],
      page: 1,
      pageSize: 1,
      totalCount: 1,
      totalPages: 1,
    });

    expect(loaded).toMatchObject({
      items: [{ invoiceNumber: 'INV-12' }],
    });
  });

  it('loads validated invoice details by invoice id', () => {
    const details: PosSalesInvoiceDetails = {
      id: 12,
      companyId: 1,
      partyId: 7,
      journalEntryId: 4,
      invoiceNumber: 'INV-12',
      invoiceDate: '2026-12-01',
      dueDate: '2026-12-15',
      currencyCode: 'BDT',
      exchangeRate: 1,
      netTotal: 100,
      taxTotal: 25,
      grandTotal: 125,
      allocatedTotal: 50,
      creditedTotal: 10,
      refundedTotal: 5,
      status: 'Posted',
      lines: [{
        id: 44,
        description: 'Office supplies',
        quantity: 2,
        unitPrice: 50,
        netAmount: 100,
        taxRatePercent: 25,
        taxAmount: 25,
        grossAmount: 125,
      }],
    };
    let loaded: PosSalesInvoiceDetails | undefined;

    api.loadSalesInvoice(1, 12).subscribe(value => loaded = value);
    http.expectOne({ method: 'GET', url: '/api/v1/companies/1/sales-invoices/12' }).flush(details);

    expect(loaded).toEqual(details);
  });
});
