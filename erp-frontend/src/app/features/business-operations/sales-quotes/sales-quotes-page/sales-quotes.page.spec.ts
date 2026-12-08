import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectorRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router } from '@angular/router';
import { of, throwError } from 'rxjs';
import { ApiService } from '../../../../core/api.service';
import { OptionDataService } from '../../../../shared/data/option-data.service';
import { FormValidationService } from '../../../../shared/services/form-validation.service';
import { NotificationService } from '../../../../shared/services/notification.service';
import { SalesQuote } from '../sales-quote.model';
import { SalesQuotesService } from '../sales-quotes.service';
import { SalesQuotesPageComponent } from './sales-quotes.page';

describe('SalesQuotesPageComponent validation', () => {
  function createPage(serviceOverrides: Partial<SalesQuotesService> = {}) {
    TestBed.configureTestingModule({
      providers: [
        FormValidationService,
        { provide: NotificationService, useValue: { success: vi.fn(), error: vi.fn() } },
      ],
    });
    const service = {
      create: vi.fn(() => of({})),
      update: vi.fn(() => of({})),
      convert: vi.fn(() => of({})),
      ...serviceOverrides,
    } as unknown as SalesQuotesService;
    const router = { navigateByUrl: vi.fn(() => Promise.resolve(true)) };
    const page = TestBed.runInInjectionContext(() => new SalesQuotesPageComponent(
      service,
      {} as OptionDataService,
      {} as ApiService,
      { markForCheck: vi.fn() } as unknown as ChangeDetectorRef,
      { snapshot: { data: {}, paramMap: { get: () => null } } } as unknown as ActivatedRoute,
      router as unknown as Router,
    ));
    return { page, service, validation: TestBed.inject(FormValidationService), router };
  }

  it('navigates quote create and edit actions to dedicated routes', () => {
    const { page, router } = createPage();
    page.supportDataLoading = false;
    const quote = { id: 12, status: 'Draft' } as SalesQuote;

    page.beginCreate();
    page.beginEdit(quote);

    expect(router.navigateByUrl).toHaveBeenNthCalledWith(1, '/sales-quotes/create');
    expect(router.navigateByUrl).toHaveBeenNthCalledWith(2, '/sales-quotes/12/edit');
  });

  it('resolves customer identity and formats quote totals for the index', () => {
    const { page } = createPage();
    page.customers = [{
      id: 7,
      partyNo: 'C-007',
      displayName: 'Northwind Traders',
      isCustomer: true,
    }];

    expect(page.getCustomerName(7)).toBe('Northwind Traders');
    expect(page.getCustomerNumber(7)).toBe('C-007');
    expect(page.getCustomerName(99)).toBe('Customer #99');
    expect(page.formatQuoteTotal('157.5')).toBe('157.50');
  });

  it('shows field-level errors and does not save invalid quote details', () => {
    const { page, service, validation } = createPage();
    page.lines = [{
      accountId: null,
      taxCodeId: null,
      description: '',
      quantity: 0,
      unitPrice: -1,
    }];

    page.save();

    expect(service.create).not.toHaveBeenCalled();
    expect(validation.messagesFor('customer')).toEqual(['Select a customer.']);
    expect(validation.messagesFor('quoteNumber')).toEqual(['Enter a quote number.']);
    expect(validation.messagesFor('account-0')).toEqual(['Select a revenue account.']);
    expect(validation.messagesFor('description-0')).toEqual(['Enter a line description.']);
    expect(validation.messagesFor('quantity-0')).toEqual(['Quantity must be greater than zero.']);
    expect(validation.messagesFor('price-0')).toEqual(['Unit price cannot be negative.']);
  });

  it('maps API validation errors back to quote and line fields', () => {
    const apiError = new HttpErrorResponse({
      status: 400,
      error: {
        errors: {
          CustomerId: ['Select a valid customer.'],
          'Lines[0].Quantity': ['Quantity exceeds the limit.'],
        },
      },
    });
    const { page, validation } = createPage({
      create: vi.fn(() => throwError(() => apiError)),
    });
    page.customerId = 1;
    page.quoteNumber = 'Q-1';
    page.quoteDate = '2026-11-18';
    page.validUntil = '2026-12-18';
    page.currencyCode = 'USD';
    page.exchangeRate = 1;
    page.lines = [{
      accountId: 2,
      taxCodeId: null,
      description: 'Service',
      quantity: 1,
      unitPrice: 100,
    }];

    page.save();

    expect(validation.messagesFor('customer')).toEqual(['Select a valid customer.']);
    expect(validation.messagesFor('quantity-0')).toEqual(['Quantity exceeds the limit.']);
  });

  it('requires a valid date order when converting a quote', () => {
    const { page, validation } = createPage();
    page.convertingQuote = {
      id: 1,
      quoteNumber: 'Q-1',
    } as never;
    page.invoiceNumber = 'INV-Q-1';
    page.invoiceDate = '2026-12-18';
    page.dueDate = '2026-11-18';

    page.convert();

    expect(validation.messagesFor('dueDate')).toEqual([
      'Due date must be on or after the invoice date.',
    ]);
  });

  it('keeps quote actions unavailable when required form options fail to load', () => {
    const notifications = { success: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      providers: [
        FormValidationService,
        { provide: NotificationService, useValue: notifications },
      ],
    });
    const page = TestBed.runInInjectionContext(() => new SalesQuotesPageComponent(
      {
        getPage: vi.fn(() => of({ items: [], page: 1, pageSize: 25, totalCount: 0, totalPages: 0 })),
      } as unknown as SalesQuotesService,
      { getOptions: vi.fn(() => of([])) } as unknown as OptionDataService,
      {
        get: vi.fn(() => throwError(() => new HttpErrorResponse({
          status: 503,
          error: { detail: 'Customer options are unavailable.' },
        }))),
      } as unknown as ApiService,
      { markForCheck: vi.fn() } as unknown as ChangeDetectorRef,
      { snapshot: { data: {}, paramMap: { get: () => null } } } as unknown as ActivatedRoute,
      { navigateByUrl: vi.fn(() => Promise.resolve(true)) } as unknown as Router,
    ));

    page.ngOnInit();
    page.beginCreate();

    expect(page.supportDataError).toBe('Customer options are unavailable.');
    expect(page.editing).toBe(false);
    expect(notifications.error).toHaveBeenCalledWith('Customer options are unavailable.');
  });
});
