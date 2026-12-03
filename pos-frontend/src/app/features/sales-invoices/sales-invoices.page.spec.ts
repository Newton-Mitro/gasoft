import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { PosApiService, PosSalesInvoice, PosSalesInvoiceDetails } from '../../core/pos-api.service';
import { PosAuthService } from '../../core/pos-auth.service';
import { SalesInvoicesPage } from './sales-invoices.page';

describe('SalesInvoicesPage', () => {
  let fixture: ComponentFixture<SalesInvoicesPage>;
  let loadSalesInvoicesPage: ReturnType<typeof vi.fn>;
  let loadSalesInvoice: ReturnType<typeof vi.fn>;

  const invoice: PosSalesInvoice = {
    id: 12,
    partyId: 7,
    invoiceNumber: 'INV-12',
    invoiceDate: '2026-12-01',
    dueDate: '2026-12-15',
    currencyCode: 'BDT',
    grandTotal: 125,
    allocatedTotal: 50,
    creditedTotal: 10,
    refundedTotal: 5,
    status: 'Posted',
    customerName: 'Rina Ahmed',
    customerNumber: 'CUS-7',
  };

  const invoiceDetails: PosSalesInvoiceDetails = {
    ...invoice,
    companyId: 1,
    journalEntryId: 4,
    exchangeRate: 1,
    netTotal: 100,
    taxTotal: 25,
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

  beforeEach(() => {
    loadSalesInvoicesPage = vi.fn(() => of({
      items: [invoice],
      page: 1,
      pageSize: 25,
      totalCount: 1,
      totalPages: 1,
    }));
    loadSalesInvoice = vi.fn(() => of(invoiceDetails));

    TestBed.configureTestingModule({
      imports: [SalesInvoicesPage],
      providers: [
        { provide: PosApiService, useValue: { loadSalesInvoicesPage, loadSalesInvoice } },
        { provide: PosAuthService, useValue: { companyId: () => 1, isAdministrator: () => false } },
        provideRouter([]),
      ],
    });

    fixture = TestBed.createComponent(SalesInvoicesPage);
    fixture.detectChanges();
  });

  it('loads paginated invoices and displays customer, due date, and payment adjustments', () => {
    expect(loadSalesInvoicesPage).toHaveBeenCalledWith(1, 1, 25);
    const content = fixture.nativeElement.textContent as string;
    expect(content).toContain('INV-12');
    expect(content).toContain('Rina Ahmed');
    expect(content).toContain('CUS-7');
    expect(content).toContain('Invoice total');
    expect(content).toContain('View');
  });

  it('shows fetched invoice line and financial details in a dismissible dialog', () => {
    const viewButton = fixture.nativeElement.querySelector('.invoice-view-button') as HTMLButtonElement;
    viewButton.click();
    fixture.detectChanges();

    expect(loadSalesInvoice).toHaveBeenCalledWith(1, invoice.id);
    expect(fixture.nativeElement.textContent).toContain('Office supplies');
    expect(fixture.nativeElement.textContent).toContain('Invoice breakdown');
    expect(fixture.nativeElement.textContent).toContain('Subtotal');
    expect(fixture.nativeElement.textContent).toContain('Credited');
    expect(fixture.nativeElement.textContent).toContain('Refunded');

    const closeButton = fixture.nativeElement.querySelector('[aria-label="Close invoice details"]') as HTMLButtonElement;
    closeButton.click();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('[role="dialog"]')).toBeNull();
  });
});
