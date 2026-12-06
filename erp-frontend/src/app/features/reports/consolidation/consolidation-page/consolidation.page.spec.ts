import { ChangeDetectorRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router } from '@angular/router';
import { of } from 'rxjs';
import { ApiService } from '../../../../core/api.service';
import { FormValidationService } from '../../../../shared/services/form-validation.service';
import { NotificationService } from '../../../../shared/services/notification.service';
import { ConsolidationService } from '../consolidation.service';
import { ConsolidationPageComponent } from './consolidation.page';

describe('ConsolidationPageComponent validation', () => {
  function createPage() {
    TestBed.configureTestingModule({
      providers: [
        FormValidationService,
        { provide: NotificationService, useValue: { success: vi.fn(), error: vi.fn() } },
      ],
    });
    const service = {
      createGroup: vi.fn(() => of({})),
      updateGroup: vi.fn(() => of({})),
      createRun: vi.fn(() => of({})),
      saveEliminations: vi.fn(() => of(undefined)),
    } as unknown as ConsolidationService;
    const api = { get: vi.fn(() => of([])) } as unknown as ApiService;
    const router = { navigateByUrl: vi.fn(() => Promise.resolve(true)) };
    const page = TestBed.runInInjectionContext(
      () => new ConsolidationPageComponent(
        {} as ActivatedRoute,
        service,
        api,
        { markForCheck: vi.fn() } as unknown as ChangeDetectorRef,
        router as unknown as Router,
      ),
    );
    return { page, service, validation: TestBed.inject(FormValidationService), router };
  }

  it('navigates group creation to its dedicated route', () => {
    const { page, router } = createPage();

    page.beginCreate();

    expect(router.navigateByUrl).toHaveBeenCalledWith('/reports/consolidation/groups/create');
  });

  it('shows field-level errors for invalid group details and company selection', () => {
    const { page, service, validation } = createPage();
    page.companies = [
      { id: 1, code: 'CO-1', legalName: 'Company One', functionalCurrencyCode: 'USD' },
      { id: 2, code: 'CO-2', legalName: 'Company Two', functionalCurrencyCode: 'USD' },
    ];
    page.currencies = [{ code: 'USD', name: 'US Dollar' }];
    page.code = 'X';
    page.name = '';
    page.reportingCurrencyCode = 'USD';
    page.selectedCompanyIds = [1];

    page.saveGroup();

    expect(service.createGroup).not.toHaveBeenCalled();
    expect(validation.messagesFor('code')).toEqual([
      'Use 2–30 letters, numbers, hyphens, or underscores.',
    ]);
    expect(validation.messagesFor('name')).toEqual([
      'Name is required and must be at most 160 characters.',
    ]);
    expect(validation.messagesFor('companyIds')).toEqual([
      'Select at least two companies in this workspace.',
    ]);
  });

  it('shows field-level errors for missing or invalid translation rates', () => {
    const { page, service, validation } = createPage();
    page.groups = [{
      id: 1,
      code: 'GROUP-1',
      name: 'Group One',
      reportingCurrencyCode: 'USD',
      companies: [
        { id: 1, code: 'CO-1', legalName: 'Company One', functionalCurrencyCode: 'USD' },
        { id: 2, code: 'CO-2', legalName: 'Company Two', functionalCurrencyCode: 'EUR' },
      ],
    }];
    page.selectedGroupId = 1;
    page.periodStart = '2026-10-01';
    page.periodEnd = '2026-10-31';
    page.translationRateInputs = {
      1: { closingRate: 1, averageRate: 1 },
      2: { closingRate: null, averageRate: 0 },
    };

    page.createRun();

    expect(service.createRun).not.toHaveBeenCalled();
    expect(validation.messagesFor('translationRate1ClosingRate')).toEqual([
      'Enter a positive closing rate within the supported range.',
    ]);
    expect(validation.messagesFor('translationRate1AverageRate')).toEqual([
      'Enter a positive average rate within the supported range.',
    ]);
  });

  it('validates elimination lines and reports an unbalanced total inline', () => {
    const { page, service, validation } = createPage();
    page.selectedGroupId = 1;
    page.currentRun = {
      id: 3,
      periodStart: '2026-10-01',
      periodEnd: '2026-10-31',
      status: 'Draft',
      reportingCurrencyCode: 'USD',
      accounts: [],
      translationRates: [],
      eliminations: [],
      translationAdjustments: [],
    };
    page.eliminationLines = [{
      accountCode: '',
      accountName: 'Cash',
      debit: 0,
      credit: 25,
      description: null,
    }];

    page.saveEliminations();

    expect(service.saveEliminations).not.toHaveBeenCalled();
    expect(validation.messagesFor('elim-code-0')).toEqual([
      'Enter an account code of 1 to 40 characters.',
    ]);

    page.eliminationLines[0].accountCode = '1000';
    page.saveEliminations();

    expect(service.saveEliminations).not.toHaveBeenCalled();
    expect(validation.messagesFor('lines')).toEqual([
      'Intercompany elimination debits and credits must balance.',
    ]);
  });
});
