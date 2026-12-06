import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router } from '@angular/router';
import { of, throwError } from 'rxjs';
import { NotificationService } from '../../../../shared/services/notification.service';
import { FormValidationService } from '../../../../shared/services/form-validation.service';
import { FixedAsset } from '../fixed-assets.model';
import { FixedAssetsPageComponent } from './fixed-assets.page';

describe('FixedAssetsPageComponent validation', () => {
  let page: FixedAssetsPageComponent;
  let service: {
    create: ReturnType<typeof vi.fn>;
    depreciate: ReturnType<typeof vi.fn>;
    dispose: ReturnType<typeof vi.fn>;
  };
  let notifications: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn> };
  let router: { navigateByUrl: ReturnType<typeof vi.fn> };
  let validation: FormValidationService;

  beforeEach(() => {
    service = {
      create: vi.fn(() => of({ id: 1 })),
      depreciate: vi.fn(() => of({})),
      dispose: vi.fn(() => of({})),
    };
    notifications = { success: vi.fn(), error: vi.fn() };
    router = { navigateByUrl: vi.fn(() => Promise.resolve(true)) };
    TestBed.configureTestingModule({
      providers: [{ provide: NotificationService, useValue: notifications }],
    });
    validation = TestBed.inject(FormValidationService);
    page = TestBed.runInInjectionContext(
      () => new FixedAssetsPageComponent(
        service as never,
        { markForCheck: vi.fn() } as never,
        { snapshot: { data: {} } } as unknown as ActivatedRoute,
        router as unknown as Router,
      ),
    );
  });

  it('navigates acquisitions to their dedicated create route', () => {
    page.beginCreate();

    expect(router.navigateByUrl).toHaveBeenCalledWith('/fixed-assets/create');
  });

  it('shows acquisition errors on the fields that need attention', () => {
    page.create();

    expect(service.create).not.toHaveBeenCalled();
    expect(validation.messagesFor('assetNumber')).toEqual(['Enter an asset number.']);
    expect(validation.messagesFor('acquisitionCost')).toEqual([
      'Acquisition cost must be greater than zero.',
    ]);
    expect(validation.messagesFor('accountingPeriodId')).toEqual([
      'Select an open acquisition period.',
    ]);
  });

  it('provides the shared acquisition preview with current form values', () => {
    page.acquisitionCost = 1250;
    page.residualValue = 250;
    page.assetNumber = 'FA-001';
    page.name = 'Laptop';

    expect(page.showAssetPreview).toBe(true);
    expect(page.assetPreviewFields).toHaveLength(8);
    expect(page.assetPreviewForm).toMatchObject({
      acquisitionCost: 1250,
      residualValue: 250,
      assetNumber: 'FA-001',
      name: 'Laptop',
      currencyCode: 'USD',
    });
  });

  it('shows server validation errors inline on matching fields', () => {
    setValidAcquisition();
    const unregisterField = validation.registerField('acquisitionCost');
    service.create.mockReturnValue(throwError(() => new HttpErrorResponse({
      status: 400,
      error: { errors: { acquisitionCost: ['Acquisition cost must use at most 2 decimal places.'] } },
    })));

    page.create();

    expect(validation.messagesFor('acquisitionCost')).toEqual([
      'Acquisition cost must use at most 2 decimal places.',
    ]);
    expect(notifications.error).not.toHaveBeenCalled();
    unregisterField();
  });

  it('validates depreciation period and journal selections independently', () => {
    page.depreciatingAsset = { inServiceDate: '2026-03-01' } as FixedAsset;

    page.postDepreciation();

    expect(service.depreciate).not.toHaveBeenCalled();
    expect(validation.messagesFor('throughAccountingPeriodId')).toEqual([
      'Select an open depreciation-through period.',
    ]);
    expect(validation.messagesFor('journalId')).toEqual(['Select an active journal.']);
  });

  it('validates disposal proceeds and account selections inline', () => {
    page.disposingAsset = {
      inServiceDate: '2026-01-01',
      assetAccountId: 10,
      accumulatedDepreciationAccountId: 11,
    } as FixedAsset;
    page.periods = [{
      id: 1,
      startsOn: '2026-02-01',
      endsOn: '2026-02-28',
      status: 'Open',
    }];
    page.disposalPeriodId = 1;
    page.disposalDate = '2026-02-28';
    page.disposalProceeds = null;

    page.dispose();

    expect(service.dispose).not.toHaveBeenCalled();
    expect(validation.messagesFor('proceeds')).toEqual([
      'Disposal proceeds must be non-negative and within the supported range.',
    ]);
    expect(validation.messagesFor('gainAccountId')).toEqual([
      'Select a revenue account for disposal gains.',
    ]);
    expect(validation.messagesFor('lossAccountId')).toEqual([
      'Select an expense account for disposal losses.',
    ]);
  });

  function setValidAcquisition(): void {
    page.assetNumber = 'FA-001';
    page.name = 'Laptop';
    page.acquisitionDate = '2026-01-10';
    page.inServiceDate = '2026-01-10';
    page.acquisitionCost = 1000;
    page.residualValue = 0;
    page.usefulLifeMonths = 60;
    page.acquisitionPeriodId = 1;
    page.acquisitionJournalId = 2;
    page.assetAccountId = 3;
    page.accumulatedDepreciationAccountId = 4;
    page.depreciationExpenseAccountId = 5;
    page.acquisitionCreditAccountId = 6;
    page.periods = [{
      id: 1,
      startsOn: '2026-01-01',
      endsOn: '2026-01-31',
      status: 'Open',
    }];
    page.journals = [{ id: 2, code: 'GEN', name: 'General' }];
    page.accounts = [
      { accountId: 3, code: '1500', name: 'Fixed assets', accountType: 'Asset' },
      { accountId: 4, code: '1550', name: 'Accumulated depreciation', accountType: 'Asset' },
      { accountId: 5, code: '6100', name: 'Depreciation expense', accountType: 'Expense' },
      { accountId: 6, code: '2000', name: 'Payables', accountType: 'Liability' },
    ];
  }
});
