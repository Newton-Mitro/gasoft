import { ChangeDetectorRef, Component, OnInit, inject } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { Observable } from 'rxjs';
import { errorMessage } from '../../../../shared/utils/page-utils';
import { PaginationComponent, PageChange } from '../../../../shared/components/pagination/pagination.component';
import {
  FixedAsset,
  FixedAssetAccount,
  FixedAssetCreatePayload,
  FixedAssetPeriod,
  FixedAssetSetup,
  PagedFixedAssetSetup,
} from '../fixed-assets.model';
import { FixedAssetsService } from '../fixed-assets.service';
import { NotificationService } from '../../../../shared/services/notification.service';
import { FieldValidationDirective } from '../../../../shared/directives/field-validation.directive';
import { SearchableSelectDirective } from '../../../../shared/directives/searchable-select.directive';
import { InputComponent } from '../../../../shared/components/input/input.component';
import { Field } from '../../../../shared/models/shared.models';
import {
  RecordPreviewComponent,
  shouldShowRecordPreview,
} from '../../../../shared/components/record-preview/record-preview.component';
import {
  FormValidationErrors,
  FormValidationService,
} from '../../../../shared/services/form-validation.service';

@Component({
  selector: 'app-fixed-assets-page',
  imports: [
    FormsModule,
    PaginationComponent,
    FieldValidationDirective,
    SearchableSelectDirective,
    InputComponent,
    RecordPreviewComponent,
  ],
  templateUrl: './fixed-assets.page.html',
  styleUrls: ['../../../../shared/styles/feature-page.css', './fixed-assets.page.css'],
})
export class FixedAssetsPageComponent implements OnInit {
  readonly notifications = inject(NotificationService);
  private readonly formValidation = inject(FormValidationService);
  assets: FixedAsset[] = [];
  periods: FixedAssetPeriod[] = [];
  journals: FixedAssetSetup['journals'] = [];
  accounts: FixedAssetAccount[] = [];
  depreciationHistory: FixedAssetSetup['depreciationHistory'] = [];
  page = 1;
  pageSize = 25;
  totalCount = 0;
  totalPages = 0;
  currencyCode = 'USD';
  creating = false;
  depreciatingAsset: FixedAsset | null = null;
  disposingAsset: FixedAsset | null = null;
  loading = true;
  saving = false;
  error = '';
  success = '';

  assetNumber = '';
  name = '';
  description = '';
  acquisitionDate = new Date().toISOString().slice(0, 10);
  inServiceDate = new Date().toISOString().slice(0, 10);
  acquisitionCost: number | null = null;
  residualValue: number | null = 0;
  usefulLifeMonths: number | null = 60;
  acquisitionPeriodId: number | null = null;
  acquisitionJournalId: number | null = null;
  assetAccountId: number | null = null;
  accumulatedDepreciationAccountId: number | null = null;
  depreciationExpenseAccountId: number | null = null;
  acquisitionCreditAccountId: number | null = null;

  depreciationThroughPeriodId: number | null = null;
  depreciationJournalId: number | null = null;

  disposalPeriodId: number | null = null;
  disposalJournalId: number | null = null;
  disposalDate = '';
  disposalProceeds: number | null = 0;
  disposalCashAccountId: number | null = null;
  disposalGainAccountId: number | null = null;
  disposalLossAccountId: number | null = null;
  readonly assetPreviewFields: Field[] = [
    { key: 'acquisitionCost', label: 'Acquisition cost', type: 'number' },
    { key: 'assetNumber', label: 'Asset number' },
    { key: 'name', label: 'Asset name' },
    { key: 'acquisitionDate', label: 'Acquisition date', type: 'date' },
    { key: 'inServiceDate', label: 'In-service date', type: 'date' },
    { key: 'residualValue', label: 'Residual value', type: 'number' },
    { key: 'usefulLifeMonths', label: 'Useful life (months)', type: 'number' },
    { key: 'currencyCode', label: 'Currency' },
  ];

  constructor(
    private readonly service: FixedAssetsService,
    private readonly changeDetector: ChangeDetectorRef,
    private readonly route: ActivatedRoute,
    private readonly router: Router,
  ) {}

  ngOnInit(): void {
    this.load();
  }

  get assetAccounts(): FixedAssetAccount[] {
    return this.accounts.filter(account => account.accountType === 'Asset');
  }

  get expenseAccounts(): FixedAssetAccount[] {
    return this.accounts.filter(account => account.accountType === 'Expense');
  }

  get revenueAccounts(): FixedAssetAccount[] {
    return this.accounts.filter(account => account.accountType === 'Revenue');
  }

  get fundingAccounts(): FixedAssetAccount[] {
    return this.accounts.filter(account => account.accountType === 'Asset' || account.accountType === 'Liability');
  }

  get openPeriods(): FixedAssetPeriod[] {
    return this.periods.filter(period => period.status === 'Open');
  }

  get showAssetPreview(): boolean {
    return shouldShowRecordPreview('fixed-assets', 'create', this.assetPreviewFields);
  }

  get assetPreviewForm(): Record<string, unknown> {
    return {
      acquisitionCost: this.acquisitionCost,
      assetNumber: this.assetNumber,
      name: this.name,
      acquisitionDate: this.acquisitionDate,
      inServiceDate: this.inServiceDate,
      residualValue: this.residualValue,
      usefulLifeMonths: this.usefulLifeMonths,
      currencyCode: this.currencyCode,
    };
  }

  onPageChange(change: PageChange): void {
    this.page = change.page;
    this.pageSize = change.pageSize;
    this.load();
  }

  beginCreate(): void {
    void this.router.navigateByUrl('/fixed-assets/create');
  }

  private initializeCreate(): void {
    this.formValidation.clear();
    this.resetForms();
    this.creating = true;
    this.error = '';
    this.success = '';
  }

  create(): void {
    this.formValidation.clear();
    const validationErrors = validateCreate(this);
    this.formValidation.setErrors(validationErrors);
    if (Object.keys(validationErrors).length) return;
    const payload: FixedAssetCreatePayload = {
      assetNumber: this.assetNumber.trim(),
      name: this.name.trim(),
      description: this.description.trim() || null,
      acquisitionDate: this.acquisitionDate,
      inServiceDate: this.inServiceDate,
      acquisitionCost: Number(this.acquisitionCost),
      residualValue: Number(this.residualValue),
      usefulLifeMonths: Number(this.usefulLifeMonths),
      accountingPeriodId: Number(this.acquisitionPeriodId),
      journalId: Number(this.acquisitionJournalId),
      assetAccountId: Number(this.assetAccountId),
      accumulatedDepreciationAccountId: Number(this.accumulatedDepreciationAccountId),
      depreciationExpenseAccountId: Number(this.depreciationExpenseAccountId),
      creditAccountId: Number(this.acquisitionCreditAccountId),
    };
    this.submit(() => this.service.create(payload), 'Asset acquired and posted to the ledger.', () => {
      void this.router.navigateByUrl('/fixed-assets');
    });
  }

  beginDepreciation(asset: FixedAsset): void {
    this.formValidation.clear();
    this.creating = false;
    this.disposingAsset = null;
    this.depreciatingAsset = asset;
    this.depreciationThroughPeriodId = this.openPeriods
      .filter(period => period.endsOn >= asset.inServiceDate)
      .at(0)?.id ?? null;
    this.depreciationJournalId = null;
    this.error = '';
    this.success = '';
  }

  postDepreciation(): void {
    this.formValidation.clear();
    const asset = this.depreciatingAsset;
    const validationErrors = validateDepreciation(this);
    this.formValidation.setErrors(validationErrors);
    if (!asset || Object.keys(validationErrors).length) return;
    this.submit(
      () => this.service.depreciate(asset.id, Number(this.depreciationThroughPeriodId), Number(this.depreciationJournalId)),
      'Depreciation posted for all due open periods through the selected period.',
      () => {
        this.depreciatingAsset = null;
        this.load();
      },
    );
  }

  beginDisposal(asset: FixedAsset): void {
    this.formValidation.clear();
    this.creating = false;
    this.depreciatingAsset = null;
    this.disposingAsset = asset;
    const period = this.openPeriods.find(candidate => candidate.endsOn >= asset.inServiceDate);
    this.disposalPeriodId = period?.id ?? null;
    this.disposalDate = period?.endsOn ?? '';
    this.disposalProceeds = 0;
    this.disposalJournalId = null;
    this.disposalCashAccountId = null;
    this.disposalGainAccountId = null;
    this.disposalLossAccountId = null;
    this.error = '';
    this.success = '';
  }

  onDisposalPeriodChange(value: string | number): void {
    this.disposalPeriodId = Number(value);
    this.disposalDate = this.periods.find(period => period.id === this.disposalPeriodId)?.endsOn ?? '';
  }

  dispose(): void {
    const asset = this.disposingAsset;
    this.formValidation.clear();
    const validationErrors = validateDisposal(this);
    this.formValidation.setErrors(validationErrors);
    if (!asset || Object.keys(validationErrors).length) return;
    this.submit(() => this.service.dispose(asset.id, {
      disposalDate: this.disposalDate,
      proceeds: Number(this.disposalProceeds),
      accountingPeriodId: Number(this.disposalPeriodId),
      journalId: Number(this.disposalJournalId),
      cashAccountId: Number(this.disposalCashAccountId ?? 0),
      gainAccountId: Number(this.disposalGainAccountId),
      lossAccountId: Number(this.disposalLossAccountId),
    }), 'Asset disposed and gain or loss posted to the ledger.', () => {
      this.disposingAsset = null;
      this.load();
    });
  }

  cancel(): void {
    this.formValidation.clear();
    if (this.route.snapshot.data['view'] === 'create') {
      void this.router.navigateByUrl('/fixed-assets');
      return;
    }
    this.creating = false;
    this.depreciatingAsset = null;
    this.disposingAsset = null;
    this.error = '';
  }

  formatCurrency(value: number): string {
    if (!Number.isFinite(value)) return '—';
    return new Intl.NumberFormat(undefined, {
      style: 'currency',
      currency: this.currencyCode,
      maximumFractionDigits: 2,
    }).format(value);
  }

  assetDepreciation(assetId: number): FixedAssetSetup['depreciationHistory'] {
    return this.depreciationHistory.filter(item => item.assetId === assetId);
  }

  private submit(
    request: () => Observable<unknown>,
    message: string,
    onSuccess: () => void,
  ): void {
    this.saving = true;
    this.error = '';
    this.success = '';
    request().subscribe({
      next: () => {
        this.saving = false;
        this.formValidation.clear();
        this.notifications.success(message);
        this.success = '';
        onSuccess();
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.showServerValidationErrors(error, 'Could not complete the fixed-asset operation.');
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private load(): void {
    this.loading = true;
    this.service.getPage(this.page, this.pageSize).subscribe({
      next: result => {
        this.applySetup(result);
        this.loading = false;
        if (this.route.snapshot.data['view'] === 'create') {
          this.initializeCreate();
        }
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not load fixed assets.'));
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private applySetup(result: PagedFixedAssetSetup): void {
    this.currencyCode = result.currencyCode;
    this.assets = result.assets.items;
    this.page = result.assets.page;
    this.pageSize = result.assets.pageSize;
    this.totalCount = result.assets.totalCount;
    this.totalPages = result.assets.totalPages;
    this.periods = result.periods;
    this.journals = result.journals;
    this.accounts = result.accounts;
    this.depreciationHistory = result.depreciationHistory;
  }

  private showServerValidationErrors(error: unknown, fallback: string): void {
    const validationErrors = serverValidationErrors(error);
    if (!Object.keys(validationErrors).length) {
      this.notifications.error(errorMessage(error, fallback));
      return;
    }

    this.formValidation.setErrors(validationErrors);
    if (Object.keys(this.formValidation.unmatchedErrors()).length) {
      const message = errorMessage(error, fallback);
      if (message) this.notifications.error(message);
    }
  }

  private resetForms(): void {
    this.depreciatingAsset = null;
    this.disposingAsset = null;
    this.assetNumber = '';
    this.name = '';
    this.description = '';
    this.acquisitionDate = new Date().toISOString().slice(0, 10);
    this.inServiceDate = this.acquisitionDate;
    this.acquisitionCost = null;
    this.residualValue = 0;
    this.usefulLifeMonths = 60;
    this.acquisitionPeriodId = this.openPeriods[0]?.id ?? null;
    this.acquisitionJournalId = null;
    this.assetAccountId = null;
    this.accumulatedDepreciationAccountId = null;
    this.depreciationExpenseAccountId = null;
    this.acquisitionCreditAccountId = null;
  }
}

function validateCreate(page: FixedAssetsPageComponent): FormValidationErrors {
  const errors: FormValidationErrors = {};
  const assetNumber = page.assetNumber.trim();
  const name = page.name.trim();
  const description = page.description.trim();

  if (!assetNumber) errors['assetNumber'] = ['Enter an asset number.'];
  else if (assetNumber.length > 40) errors['assetNumber'] = ['Asset number must be 40 characters or fewer.'];
  if (!name) errors['name'] = ['Enter an asset name.'];
  else if (name.length > 160) errors['name'] = ['Asset name must be 160 characters or fewer.'];
  if (description.length > 500) errors['description'] = ['Description must be 500 characters or fewer.'];

  if (!isDateOnly(page.acquisitionDate)) errors['acquisitionDate'] = ['Enter a valid acquisition date.'];
  if (!isDateOnly(page.inServiceDate)) errors['inServiceDate'] = ['Enter a valid in-service date.'];
  else if (isDateOnly(page.acquisitionDate) && page.inServiceDate < page.acquisitionDate) {
    errors['inServiceDate'] = ['In-service date must be on or after the acquisition date.'];
  }

  const cost = page.acquisitionCost;
  if (cost === null || !Number.isFinite(cost) || cost <= 0) {
    errors['acquisitionCost'] = ['Acquisition cost must be greater than zero.'];
  } else if (cost > 99_999_999_999_999.99) {
    errors['acquisitionCost'] = ['Acquisition cost is above the supported maximum.'];
  }
  const residual = page.residualValue;
  if (residual === null || !Number.isFinite(residual) || residual < 0) {
    errors['residualValue'] = ['Residual value must be zero or greater.'];
  } else if (cost !== null && Number.isFinite(cost) && residual > cost) {
    errors['residualValue'] = ['Residual value cannot exceed acquisition cost.'];
  }
  const usefulLife = page.usefulLifeMonths;
  if (usefulLife === null || !Number.isInteger(usefulLife) || usefulLife < 1 || usefulLife > 1200) {
    errors['usefulLifeMonths'] = ['Useful life must be from 1 to 1200 whole months.'];
  }

  const period = page.openPeriods.find(item => item.id === page.acquisitionPeriodId);
  if (!period) errors['accountingPeriodId'] = ['Select an open acquisition period.'];
  else if (isDateOnly(page.acquisitionDate) &&
    (page.acquisitionDate < period.startsOn || page.acquisitionDate > period.endsOn)) {
    errors['accountingPeriodId'] = ['Select an open period that contains the acquisition date.'];
  }
  if (!page.journals.some(item => item.id === page.acquisitionJournalId)) {
    errors['journalId'] = ['Select an active journal.'];
  }

  if (!page.assetAccounts.some(item => item.accountId === page.assetAccountId)) {
    errors['assetAccountId'] = ['Select a fixed asset account.'];
  }
  if (!page.assetAccounts.some(item => item.accountId === page.accumulatedDepreciationAccountId)) {
    errors['accumulatedDepreciationAccountId'] = ['Select an accumulated depreciation asset account.'];
  }
  if (page.assetAccountId && page.assetAccountId === page.accumulatedDepreciationAccountId) {
    errors['accumulatedDepreciationAccountId'] = ['Choose an account different from the fixed asset account.'];
  }
  if (!page.expenseAccounts.some(item => item.accountId === page.depreciationExpenseAccountId)) {
    errors['depreciationExpenseAccountId'] = ['Select a depreciation expense account.'];
  }
  if (!page.fundingAccounts.some(item => item.accountId === page.acquisitionCreditAccountId)) {
    errors['creditAccountId'] = ['Select an asset or liability credit account.'];
  } else if (page.acquisitionCreditAccountId === page.assetAccountId ||
    page.acquisitionCreditAccountId === page.accumulatedDepreciationAccountId) {
    errors['creditAccountId'] = ['Choose an account different from the fixed asset accounts.'];
  }
  return errors;
}

function validateDepreciation(page: FixedAssetsPageComponent): FormValidationErrors {
  const errors: FormValidationErrors = {};
  const period = page.openPeriods.find(item => item.id === page.depreciationThroughPeriodId);
  if (!period) {
    errors['throughAccountingPeriodId'] = ['Select an open depreciation-through period.'];
  } else if (page.depreciatingAsset && period.endsOn < page.depreciatingAsset.inServiceDate) {
    errors['throughAccountingPeriodId'] = ['Select a period on or after the asset in-service date.'];
  }
  if (!page.journals.some(item => item.id === page.depreciationJournalId)) {
    errors['journalId'] = ['Select an active journal.'];
  }
  return errors;
}

function validateDisposal(page: FixedAssetsPageComponent): FormValidationErrors {
  const errors: FormValidationErrors = {};
  const period = page.openPeriods.find(item => item.id === page.disposalPeriodId);
  if (!period) {
    errors['accountingPeriodId'] = ['Select an open disposal period.'];
  } else if (page.disposalDate !== period.endsOn ||
    (page.disposingAsset && page.disposalDate < page.disposingAsset.inServiceDate)) {
    errors['accountingPeriodId'] = ['The disposal date must be the end of the selected period and on or after the in-service date.'];
  }

  if (page.disposalProceeds === null || !Number.isFinite(page.disposalProceeds) ||
    page.disposalProceeds < 0 || page.disposalProceeds > 99_999_999_999_999.99) {
    errors['proceeds'] = ['Disposal proceeds must be non-negative and within the supported range.'];
  }
  if (!page.journals.some(item => item.id === page.disposalJournalId)) {
    errors['journalId'] = ['Select an active journal.'];
  }
  if (page.disposalProceeds !== null && page.disposalProceeds > 0 &&
    !page.assetAccounts.some(item => item.accountId === page.disposalCashAccountId)) {
    errors['cashAccountId'] = ['Select an asset account for disposal proceeds.'];
  }
  if (page.disposalProceeds !== null && page.disposalProceeds > 0 && page.disposingAsset &&
    [page.disposingAsset.assetAccountId, page.disposingAsset.accumulatedDepreciationAccountId]
      .includes(page.disposalCashAccountId ?? 0)) {
    errors['cashAccountId'] = ['Choose a proceeds account different from the asset accounts being disposed.'];
  }
  if (!page.revenueAccounts.some(item => item.accountId === page.disposalGainAccountId)) {
    errors['gainAccountId'] = ['Select a revenue account for disposal gains.'];
  }
  if (!page.expenseAccounts.some(item => item.accountId === page.disposalLossAccountId)) {
    errors['lossAccountId'] = ['Select an expense account for disposal losses.'];
  }
  return errors;
}

function serverValidationErrors(error: unknown): FormValidationErrors {
  if (!(error instanceof HttpErrorResponse) ||
    (error.status !== 400 && error.status !== 422) ||
    !error.error || typeof error.error !== 'object' ||
    !('errors' in error.error) || !error.error.errors || typeof error.error.errors !== 'object') {
    return {};
  }

  return Object.fromEntries(
    Object.entries(error.error.errors).flatMap(([field, messages]) => {
      const fieldMessages = Array.isArray(messages)
        ? messages.filter((message): message is string => typeof message === 'string' && !!message.trim())
        : typeof messages === 'string' && messages.trim()
          ? [messages]
          : [];
      return fieldMessages.length ? [[field, fieldMessages]] : [];
    }),
  );
}

function isDateOnly(value: string): boolean {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const date = new Date(`${value}T00:00:00.000Z`);
  return !Number.isNaN(date.valueOf()) && date.toISOString().slice(0, 10) === value;
}
