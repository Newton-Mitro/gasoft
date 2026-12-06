import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectorRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router } from '@angular/router';
import { of, throwError } from 'rxjs';
import { OptionDataService } from '../../../../shared/data/option-data.service';
import { FormValidationService } from '../../../../shared/services/form-validation.service';
import { NotificationService } from '../../../../shared/services/notification.service';
import { SalesCreditNote } from '../sales-credit-note.model';
import { SalesInvoiceService } from '../../sales-invoices/sales-invoice.service';
import { SalesCreditNotesService } from '../sales-credit-notes.service';
import { SalesCreditNotesPageComponent } from './sales-credit-notes.page';

describe('SalesCreditNotesPageComponent support data', () => {
  function configureTestBed() {
    TestBed.configureTestingModule({
      providers: [
        FormValidationService,
        { provide: NotificationService, useValue: { success: vi.fn(), error: vi.fn() } },
      ],
    });
  }

  it('navigates credit-note creation to its dedicated route', () => {
    configureTestBed();
    const router = { navigateByUrl: vi.fn(() => Promise.resolve(true)) };
    const page = TestBed.runInInjectionContext(() => new SalesCreditNotesPageComponent(
      {} as SalesCreditNotesService,
      {} as SalesInvoiceService,
      {} as OptionDataService,
      { markForCheck: vi.fn() } as unknown as ChangeDetectorRef,
      { snapshot: { data: {} } } as unknown as ActivatedRoute,
      router as unknown as Router,
    ));
    page.supportDataLoading = false;

    page.beginCreate();

    expect(router.navigateByUrl).toHaveBeenCalledWith('/sales-credit-notes/create');
  });

  it('keeps credit-note actions unavailable when required form options fail to load', () => {
    const notifications = { success: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      providers: [FormValidationService, { provide: NotificationService, useValue: notifications }],
    });
    const page = TestBed.runInInjectionContext(() => new SalesCreditNotesPageComponent(
      {
        getPage: vi.fn(() => of({ items: [], page: 1, pageSize: 25, totalCount: 0, totalPages: 0 })),
      } as unknown as SalesCreditNotesService,
      {
        getAll: vi.fn(() => throwError(() => new HttpErrorResponse({
          status: 503,
          error: { detail: 'Invoice options are unavailable.' },
        }))),
      } as unknown as SalesInvoiceService,
      { getOptions: vi.fn(() => of([])) } as unknown as OptionDataService,
      { markForCheck: vi.fn() } as unknown as ChangeDetectorRef,
      { snapshot: { data: {} } } as unknown as ActivatedRoute,
      { navigateByUrl: vi.fn(() => Promise.resolve(true)) } as unknown as Router,
    ));

    page.ngOnInit();
    page.beginCreate();

    expect(page.supportDataError).toBe('Invoice options are unavailable.');
    expect(page.creating).toBe(false);
    expect(notifications.error).toHaveBeenCalledWith('Invoice options are unavailable.');
  });

  it('shows credit-note list failures instead of presenting them as an empty list', () => {
    configureTestBed();
    const serviceError = new HttpErrorResponse({
      status: 500,
      error: { title: 'Credit note listing failed.' },
    });
    const service = {
      getPage: vi.fn(() => throwError(() => serviceError)),
    };
    const page = TestBed.runInInjectionContext(() => new SalesCreditNotesPageComponent(
      service as unknown as SalesCreditNotesService,
      { getAll: vi.fn(() => of([])) } as unknown as SalesInvoiceService,
      { getOptions: vi.fn(() => of([])) } as unknown as OptionDataService,
      { markForCheck: vi.fn() } as unknown as ChangeDetectorRef,
      { snapshot: { data: {} } } as unknown as ActivatedRoute,
      { navigateByUrl: vi.fn(() => Promise.resolve(true)) } as unknown as Router,
    ));

    page.ngOnInit();

    expect(page.error).toBe('Credit note listing failed.');
    expect(page.notes).toEqual([]);
    expect(page.loading).toBe(false);
  });

  it('shows the source invoice and positive credit quantities in the live draft preview', () => {
    configureTestBed();
    const page = TestBed.runInInjectionContext(() => new SalesCreditNotesPageComponent(
      {} as SalesCreditNotesService,
      { getAll: vi.fn(() => of([])) } as unknown as SalesInvoiceService,
      { getOptions: vi.fn(() => of([])) } as unknown as OptionDataService,
      { markForCheck: vi.fn() } as unknown as ChangeDetectorRef,
      { snapshot: { data: {} } } as unknown as ActivatedRoute,
      { navigateByUrl: vi.fn(() => Promise.resolve(true)) } as unknown as Router,
    ));
    page.invoices = [{
      id: 7,
      partyId: 3,
      invoiceNumber: 'INV-7',
      invoiceDate: '2026-11-10',
      dueDate: '2026-12-10',
      currencyCode: 'USD',
      exchangeRate: 1,
      grandTotal: 50,
      allocatedTotal: 0,
      creditedTotal: 0,
      refundedTotal: 0,
      status: 'Posted',
      lines: [{
        id: 9,
        accountId: 10,
        taxCodeId: null,
        description: 'Consulting',
        quantity: 2,
        unitPrice: 25,
      }],
    }];
    page.selectedInvoiceId = 7;
    page.creditNoteNumber = 'CN-7';
    page.creditNoteDate = '2026-12-01';
    page.reason = 'Returned service';
    page.lines = [{
      invoiceLineId: 9,
      description: 'Consulting',
      originalQuantity: 2,
      quantity: 1,
    }];

    expect(page.selectedInvoice()?.invoiceNumber).toBe('INV-7');
    expect(page.creditNoteNumber).toBe('CN-7');
    expect(page.creditNoteDate).toBe('2026-12-01');
    expect(page.previewLines).toEqual([{
      invoiceLineId: 9,
      description: 'Consulting',
      originalQuantity: 2,
      quantity: 1,
    }]);

    page.lines[0].quantity = 0;
    expect(page.previewLines).toEqual([]);
  });

  it('loads invoice line details before building a credit note', () => {
    configureTestBed();
    const summaryInvoice = {
      id: 7,
      partyId: 3,
      invoiceNumber: 'INV-7',
      invoiceDate: '2026-11-10',
      dueDate: '2026-12-10',
      currencyCode: 'USD',
      exchangeRate: 1,
      grandTotal: 50,
      allocatedTotal: 0,
      creditedTotal: 0,
      refundedTotal: 0,
      status: 'Posted',
    };
    const detailedInvoice = {
      ...summaryInvoice,
      lines: [{
        id: 9,
        accountId: 10,
        taxCodeId: null,
        description: 'Consulting',
        quantity: 2,
        unitPrice: 25,
      }],
    };
    const invoicesService = {
      getAll: vi.fn(() => of([summaryInvoice])),
      getById: vi.fn(() => of(detailedInvoice)),
    };
    const service = {
      getPage: vi.fn(() => of({ items: [], page: 1, pageSize: 25, totalCount: 0, totalPages: 0 })),
      create: vi.fn(() => of({})),
      refund: vi.fn(() => of({})),
    };
    const page = TestBed.runInInjectionContext(() => new SalesCreditNotesPageComponent(
      service as unknown as SalesCreditNotesService,
      invoicesService as unknown as SalesInvoiceService,
      { getOptions: vi.fn(() => of([])) } as unknown as OptionDataService,
      { markForCheck: vi.fn() } as unknown as ChangeDetectorRef,
      { snapshot: { data: {} } } as unknown as ActivatedRoute,
      { navigateByUrl: vi.fn(() => Promise.resolve(true)) } as unknown as Router,
    ));

    page.ngOnInit();
    page.beginCreate();
    page.selectInvoice(7);

    expect(invoicesService.getById).toHaveBeenCalledWith(7);
    expect(page.lines).toEqual([{
      invoiceLineId: 9,
      description: 'Consulting',
      originalQuantity: 2,
      quantity: 0,
    }]);
    expect(page.sourceUnitPrice(9)).toBe(25);

    page.creditNoteNumber = 'CN-7';
    page.creditNoteDate = '2026-02-31';
    page.reason = 'Returned goods';
    page.lines[0].quantity = 1;
    page.create();
    expect(service.create).not.toHaveBeenCalled();
    expect(page.error).toBe('Enter a valid credit note date.');

    page.refundingNote = {
      id: 8,
      status: 'Posted',
      refundableAmount: 50,
    } as SalesCreditNote;
    page.refundNumber = 'RF-8';
    page.refundDate = '2026-02-31';
    page.refundAmount = 25;
    page.refundJournalId = 2;
    page.refundPeriodId = 3;
    page.cashAccountId = 4;
    page.refund();
    expect(service.refund).not.toHaveBeenCalled();
    expect(page.error).toContain('valid date');
  });
});
