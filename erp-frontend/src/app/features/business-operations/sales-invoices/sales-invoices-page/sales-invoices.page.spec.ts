import { ChangeDetectorRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute, Router } from '@angular/router';
import { of, throwError } from 'rxjs';
import { ApiService } from '../../../../core/api.service';
import { BusinessService } from '../../data-access/business.service';
import { OptionDataService } from '../../../../shared/data/option-data.service';
import { NotificationService } from '../../../../shared/services/notification.service';
import { SalesInvoiceService } from '../sales-invoice.service';
import { SalesInvoicesPageComponent } from './sales-invoices.page';

describe('SalesInvoicesPageComponent validation', () => {
  function createPage(
    serviceOverrides: Partial<SalesInvoiceService> = {},
    routeData: Record<string, unknown> = {},
    recordId: string | null = null,
  ) {
    TestBed.configureTestingModule({
      providers: [
        { provide: NotificationService, useValue: { success: vi.fn(), error: vi.fn() } },
      ],
    });
    const invoices = {
      create: vi.fn(() => of({})),
      update: vi.fn(() => of({})),
      getPage: vi.fn(() => of({ items: [], page: 1, pageSize: 25, totalCount: 0, totalPages: 0 })),
      ...serviceOverrides,
    } as unknown as SalesInvoiceService;
    const api = { get: vi.fn(() => of([])) };
    const optionData = { getOptions: vi.fn(() => of([])) };
    const page = TestBed.runInInjectionContext(() => new SalesInvoicesPageComponent(
      {
        data: of(routeData),
        paramMap: of({ get: (key: string) => key === 'recordId' ? recordId : null }),
      } as unknown as ActivatedRoute,
      { navigateByUrl: vi.fn() } as unknown as Router,
      invoices,
      api as unknown as ApiService,
      {} as BusinessService,
      optionData as unknown as OptionDataService,
      { markForCheck: vi.fn() } as unknown as ChangeDetectorRef,
    ));
    page.view = 'create';
    page.form = {
      partyId: 1,
      invoiceNumber: 'INV-1',
      invoiceDate: '2026-11-15',
      dueDate: '2026-11-14',
      currencyCode: 'USD',
      exchangeRate: 1,
    };
    page.documentLines = [{
      accountId: 2,
      taxCodeId: null,
      description: 'Service',
      quantity: 1,
      unitPrice: 25,
    }];
    return { page, invoices, optionData, api };
  }

  it('rejects a due date before the invoice date', () => {
    const { page, invoices } = createPage();

    page.submit();

    expect(invoices.create).not.toHaveBeenCalled();
    expect(page.error).toBe('Due date must be on or after the invoice date.');
  });

  it('rejects impossible invoice dates', () => {
    const { page, invoices } = createPage();
    page.form['invoiceDate'] = '2026-02-31';
    page.form['dueDate'] = '2026-03-10';

    page.submit();

    expect(invoices.create).not.toHaveBeenCalled();
    expect(page.error).toBe('Enter a valid invoice date and due date.');
  });

  it('shows invoice list failures instead of presenting them as an empty list', () => {
    const apiError = new HttpErrorResponse({
      status: 500,
      error: { title: 'Invoice listing failed.' },
    });
    const { page, invoices } = createPage({
      getPage: vi.fn(() => throwError(() => apiError)),
    });

    page.ngOnInit();

    expect(invoices.getPage).toHaveBeenCalledWith(1, 25);
    expect(page.error).toBe('Invoice listing failed.');
    expect(page.rows).toEqual([]);
    expect(page.loading).toBe(false);
  });

  it('formats customer identity for the invoice list and falls back when unavailable', () => {
    const { page } = createPage();
    page.customers = [{ id: 7, partyNo: 'C-007', displayName: 'Northwind Ltd.', isCustomer: true }];

    expect(page.getCustomerName(7)).toBe('Northwind Ltd.');
    expect(page.getCustomerNumber(7)).toBe('C-007');
    expect(page.getCustomerName(8)).toBe('Customer #8');
    expect(page.getCustomerNumber(8)).toBeNull();
    expect(page.formatNumber('1250')).toBe('1,250.00');
  });

  it('loads the invoice and supporting labels for the read-only view', () => {
    const invoice = {
      id: 5,
      partyId: 7,
      invoiceNumber: 'INV-5',
      invoiceDate: '2026-11-15',
      dueDate: '2026-12-15',
      currencyCode: 'USD',
      exchangeRate: '1.000000',
      grandTotal: '25.00',
      allocatedTotal: '0.00',
      creditedTotal: '0.00',
      refundedTotal: '0.00',
      status: 'Posted',
      lines: [{ id: 1, accountId: 9, taxCodeId: null, description: 'Service', quantity: '1', unitPrice: '25' }],
    };
    const { page, invoices, optionData } = createPage(
      { getById: vi.fn(() => of(invoice)) },
      { view: 'show' },
      '5',
    );

    page.ngOnInit();

    expect(page.view).toBe('show');
    expect(invoices.getById).toHaveBeenCalledWith(5);
    expect(page.currentInvoice).toEqual(invoice);
    expect(page.loading).toBe(false);
    expect(optionData.getOptions).toHaveBeenCalledTimes(4);
  });
});
