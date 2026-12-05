import { TestBed } from '@angular/core/testing';
import { HotToastService } from '@ngxpert/hot-toast';
import { of } from 'rxjs';
import { AuthService } from '../../core/auth.service';
import { CommerceApiService, Company, Invoice } from './commerce-api.service';
import { CommerceSales } from './commerce-sales';

describe('CommerceSales pagination', () => {
  it('requests invoice pages from the API and applies server totals', () => {
    let requestedPage: [number, number, number] | null = null;
    const invoice = {
      id: 17,
      partyId: 3,
      invoiceNumber: 'INV-17',
      invoiceDate: '2026-12-01',
      dueDate: '2026-12-31',
      currencyCode: 'BDT',
      grandTotal: 125,
      status: 'Posted',
      customerName: 'A customer',
      lines: [],
    } satisfies Invoice;

    TestBed.configureTestingModule({
      imports: [CommerceSales],
      providers: [
        { provide: AuthService, useValue: {} },
        {
          provide: CommerceApiService,
          useValue: {
            getInvoicesPage: (companyId: number, page: number, pageSize: number) => {
              requestedPage = [companyId, page, pageSize];
              return of({ items: [invoice], page, pageSize, totalCount: 126, totalPages: 3 });
            },
          },
        },
        { provide: HotToastService, useValue: {} },
      ],
    });

    const component = TestBed.createComponent(CommerceSales).componentInstance;
    component.company = {
      id: 42,
      code: 'ACME',
      legalName: 'Acme',
      functionalCurrencyCode: 'BDT',
    } satisfies Company;

    component.onInvoicePageChange({ page: 2, pageSize: 50 });

    expect(requestedPage).toEqual([42, 2, 50]);
    expect(component.invoices).toEqual([invoice]);
    expect(component.invoicePage).toBe(2);
    expect(component.invoicePageSize).toBe(50);
    expect(component.totalInvoiceCount).toBe(126);
    expect(component.invoiceTotalPages).toBe(3);
  });
});
