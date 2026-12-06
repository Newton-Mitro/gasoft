import { ChangeDetectorRef, Component, DestroyRef, OnInit, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { forkJoin } from 'rxjs';
import { ApiService } from '../../../../core/api.service';
import { errorMessage } from '../../../../shared/utils/page-utils';
import {
  ConsolidationElimination,
  ConsolidationCompany,
  ConsolidationGroup,
  ConsolidationRateInput,
  ConsolidationRun,
  ConsolidationRunSummary,
} from '../consolidation.model';
import { ConsolidationService } from '../consolidation.service';
import { NotificationService } from '../../../../shared/services/notification.service';
import { FormValidationErrors, FormValidationService } from '../../../../shared/services/form-validation.service';
import { FieldValidationDirective } from '../../../../shared/directives/field-validation.directive';
import { SearchableSelectDirective } from '../../../../shared/directives/searchable-select.directive';
import { InputComponent } from '../../../../shared/components/input/input.component';

@Component({
  selector: 'app-consolidation-page',
  imports: [FormsModule, FieldValidationDirective, SearchableSelectDirective, InputComponent],
  templateUrl: './consolidation.page.html',
  styleUrls: ['../../../../shared/styles/feature-page.css', './consolidation.page.css'],
})
export class ConsolidationPageComponent implements OnInit {
  readonly notifications = inject(NotificationService);
  private readonly formValidation = inject(FormValidationService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly unregisterValidationFields = ['companyIds', 'period', 'translationRates', 'lines']
    .map(field => this.formValidation.registerField(field));
  groups: ConsolidationGroup[] = [];
  companies: ConsolidationCompany[] = [];
  runs: ConsolidationRunSummary[] = [];
  selectedGroupId: number | null = null;
  selectedRunId: number | null = null;
  currentRun: ConsolidationRun | null = null;
  editing = false;
  saving = false;
  loading = false;
  error = '';
  currencies: { code: string; name: string }[] = [];
  code = '';
  name = '';
  reportingCurrencyCode = '';
  selectedCompanyIds: number[] = [];
  periodEnd = new Date().toISOString().slice(0, 10);
  periodStart = `${this.periodEnd.slice(0, 7)}-01`;
  translationRateInputs: Record<number, { closingRate: number | null; averageRate: number | null }> = {};
  eliminationLines: ConsolidationElimination[] = [];
  private routeGroupId: number | null = null;
  private routeRunId: number | null = null;
  private setupLoaded = false;
  private routeView: 'index' | 'create-group' | 'edit-group' = 'index';
  private routeEditGroupId: number | null = null;

  constructor(
    private readonly route: ActivatedRoute,
    private readonly service: ConsolidationService,
    private readonly api: ApiService,
    private readonly changeDetector: ChangeDetectorRef,
    private readonly router: Router,
  ) {
    this.destroyRef.onDestroy(() => this.unregisterValidationFields.forEach(unregister => unregister()));
  }

  ngOnInit(): void {
    const view = this.route.snapshot.data['view'];
    this.routeView = view === 'create-group' || view === 'edit-group' ? view : 'index';
    this.routeEditGroupId = positiveId(this.route.snapshot.paramMap.get('groupId'));
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(params => {
      this.routeGroupId = positiveId(params.get('groupId'));
      this.routeRunId = positiveId(params.get('runId'));
      this.applyRouteSelection();
    });
    this.loading = true;
    forkJoin({
      groups: this.service.getGroups(),
      companies: this.service.getCompanies(),
      currencies: this.api.get<{ code: string; name: string }[]>('/api/v1/currencies', false),
    }).subscribe({
      next: result => {
        this.groups = result.groups;
        this.companies = result.companies;
        this.currencies = result.currencies;
        this.reportingCurrencyCode = this.companies[0]?.functionalCurrencyCode ?? '';
        this.setupLoaded = true;
        this.loading = false;
        if (this.routeView === 'create-group') {
          this.initializeCreate();
        } else if (this.routeView === 'edit-group') {
          if (this.routeEditGroupId === null ||
            !this.groups.some(group => group.id === this.routeEditGroupId)) {
            this.notifications.error('The selected consolidation group is no longer available.');
            void this.router.navigateByUrl('/reports/consolidation');
          } else {
            this.selectGroup(this.routeEditGroupId, true);
          }
        } else if (this.groups.length) {
          this.applyRouteSelection();
        } else {
          this.beginCreate();
        }
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not load consolidation setup.'));
        this.loading = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  get selectedGroup(): ConsolidationGroup | undefined {
    return this.groups.find(group => group.id === this.selectedGroupId);
  }

  formatCurrency(amount: number): string {
    return new Intl.NumberFormat(undefined, {
      style: 'currency',
      currency: this.currentRun?.reportingCurrencyCode ?? this.reportingCurrencyCode ?? 'USD',
    }).format(amount);
  }

  getCompanyName(companyId: number): string {
    return this.selectedGroup?.companies.find(company => company.id === companyId)?.legalName ?? String(companyId);
  }

  toggleCompany(companyId: number, event: Event): void {
    const checked = (event.currentTarget as HTMLInputElement).checked;
    this.selectedCompanyIds = checked
      ? [...new Set([...this.selectedCompanyIds, companyId])]
      : this.selectedCompanyIds.filter(id => id !== companyId);
    this.formValidation.clearField('companyIds');
  }

  fieldError(field: string): string {
    return this.formValidation.messagesFor(field).join(' ');
  }

  beginCreate(): void {
    void this.router.navigateByUrl('/reports/consolidation/groups/create');
  }

  private initializeCreate(): void {
    this.formValidation.clear();
    this.editing = true;
    this.selectedGroupId = null;
    this.selectedRunId = null;
    this.currentRun = null;
    this.runs = [];
    this.code = '';
    this.name = '';
    this.selectedCompanyIds = [];
    this.reportingCurrencyCode = this.companies[0]?.functionalCurrencyCode ?? '';
    this.error = '';
  }

  editGroup(): void {
    const group = this.selectedGroup;
    if (!group || this.runs.length) return;
    void this.router.navigateByUrl(`/reports/consolidation/groups/${group.id}/edit`);
  }

  private initializeEditGroup(group: ConsolidationGroup): void {
    this.formValidation.clear();
    this.editing = true;
    this.code = group.code;
    this.name = group.name;
    this.reportingCurrencyCode = group.reportingCurrencyCode;
    this.selectedCompanyIds = group.companies.map(company => company.id);
    this.error = '';
  }

  cancelEdit(): void {
    this.formValidation.clear();
    const queryParams = this.selectedGroupId ? `?groupId=${this.selectedGroupId}` : '';
    void this.router.navigateByUrl(`/reports/consolidation${queryParams}`);
  }

  saveGroup(): void {
    this.formValidation.clear();
    this.error = '';
    const payload = {
      code: this.code.trim(),
      name: this.name.trim(),
      reportingCurrencyCode: this.reportingCurrencyCode,
      companyIds: this.selectedCompanyIds,
    };
    const errors: FormValidationErrors = {};
    if (payload.code.length < 2 || payload.code.length > 30 ||
      !/^[A-Za-z0-9_-]+$/.test(payload.code)) {
      errors['code'] = ['Use 2–30 letters, numbers, hyphens, or underscores.'];
    }
    if (!payload.name || payload.name.length > 160) {
      errors['name'] = ['Name is required and must be at most 160 characters.'];
    }
    if (!this.currencies.some(currency => currency.code === payload.reportingCurrencyCode)) {
      errors['reportingCurrencyCode'] = ['Choose a supported three-letter currency code.'];
    }
    if (payload.companyIds.length < 2 ||
      payload.companyIds.some(id => !this.companies.some(company => company.id === id))) {
      errors['companyIds'] = ['Select at least two companies in this workspace.'];
    }
    if (Object.keys(errors).length) {
      this.formValidation.setErrors(errors);
      this.changeDetector.markForCheck();
      return;
    }
    this.saving = true;
    this.error = '';
    const request = this.selectedGroupId
      ? this.service.updateGroup(this.selectedGroupId, payload)
      : this.service.createGroup(payload);
    const action = this.selectedGroupId ? 'updated' : 'created';
    request.subscribe({
      next: group => {
        this.groups = [
          ...this.groups.filter(item => item.id !== group.id),
          group,
        ].sort((a, b) => a.name.localeCompare(b.name));
        this.saving = false;
        this.editing = false;
        this.notifications.success(`Consolidation group ${group.name} ${action} successfully.`);
        void this.router.navigateByUrl(`/reports/consolidation?groupId=${group.id}`);
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not save this consolidation group.'));
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  selectGroup(groupId: number | string, editAfterLoad = false): void {
    const id = Number(groupId);
    const group = this.groups.find(item => item.id === id);
    if (!group) return;
    if (editAfterLoad) this.loading = true;
    this.formValidation.clear();
    this.selectedGroupId = id;
    this.selectedRunId = null;
    this.currentRun = null;
    this.editing = false;
    this.error = '';
    this.reportingCurrencyCode = group.reportingCurrencyCode;
    this.translationRateInputs = Object.fromEntries(group.companies.map(company => [
      company.id,
      {
        closingRate: company.functionalCurrencyCode === group.reportingCurrencyCode ? 1 : null,
        averageRate: company.functionalCurrencyCode === group.reportingCurrencyCode ? 1 : null,
      },
    ]));
    this.service.getRuns(id).subscribe({
      next: runs => {
        this.runs = runs;
        if (editAfterLoad) {
          this.loading = false;
          if (runs.length) {
            this.notifications.error('Groups with consolidation runs cannot be edited.');
            void this.router.navigateByUrl(`/reports/consolidation?groupId=${id}`);
            return;
          }
          this.initializeEditGroup(group);
          this.changeDetector.markForCheck();
          return;
        }
        if (this.routeGroupId === id &&
          this.routeRunId !== null &&
          runs.some(run => run.id === this.routeRunId)) {
          this.selectRun(this.routeRunId);
        }
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not load consolidation runs.'));
        if (editAfterLoad) {
          this.loading = false;
          void this.router.navigateByUrl(`/reports/consolidation?groupId=${id}`);
        }
        this.changeDetector.markForCheck();
      },
    });
  }

  createRun(): void {
    this.formValidation.clear();
    this.error = '';
    const group = this.selectedGroup;
    if (!group || !this.selectedGroupId) {
      this.error = 'Select a consolidation group before creating a run.';
      return;
    }
    const errors: FormValidationErrors = {};
    const startIsValid = isValidDate(this.periodStart);
    const endIsValid = isValidDate(this.periodEnd);
    if (!startIsValid) errors['periodStart'] = ['Enter a valid period start date.'];
    if (!endIsValid) errors['periodEnd'] = ['Enter a valid period end date.'];
    if (startIsValid && endIsValid && this.periodStart > this.periodEnd) {
      errors['periodStart'] = ['Choose a start date on or before the period end.'];
      errors['periodEnd'] = ['Choose an end date on or after the period start.'];
    }
    if (Object.keys(errors).length) {
      this.formValidation.setErrors(errors);
      this.changeDetector.markForCheck();
      return;
    }

    const translationRates: ConsolidationRateInput[] = group.companies.map(company => ({
      companyId: company.id,
      closingRate: Number(this.translationRateInputs[company.id]?.closingRate),
      averageRate: Number(this.translationRateInputs[company.id]?.averageRate),
    }));
    const maxRate = 9_999_999_999.999999;
    translationRates.forEach((rate, index) => {
      const company = group.companies[index];
      const rateInput = this.translationRateInputs[company.id];
      const ratesMustBeOne = company.functionalCurrencyCode === group.reportingCurrencyCode;
      if (!Number.isFinite(rate.closingRate) || rate.closingRate <= 0 ||
        rate.closingRate > maxRate || ratesMustBeOne && rate.closingRate !== 1) {
        errors[`translationRate${index}ClosingRate`] = [
          ratesMustBeOne
            ? 'Use a closing rate of 1 for the reporting currency.'
            : 'Enter a positive closing rate within the supported range.',
        ];
      }
      if (!Number.isFinite(rate.averageRate) || rate.averageRate <= 0 ||
        rate.averageRate > maxRate || ratesMustBeOne && rate.averageRate !== 1) {
        errors[`translationRate${index}AverageRate`] = [
          ratesMustBeOne
            ? 'Use an average rate of 1 for the reporting currency.'
            : 'Enter a positive average rate within the supported range.',
        ];
      }
      if (!rateInput) {
        errors[`translationRate${index}ClosingRate`] = ['Enter a closing rate.'];
        errors[`translationRate${index}AverageRate`] = ['Enter an average rate.'];
      }
    });
    if (Object.keys(errors).length) {
      this.formValidation.setErrors(errors);
      this.changeDetector.markForCheck();
      return;
    }
    this.saving = true;
    this.error = '';
    this.service.createRun(this.selectedGroupId, this.periodStart, this.periodEnd, translationRates).subscribe({
      next: run => {
        this.currentRun = run;
        this.eliminationLines = run.eliminations;
        this.selectedRunId = run.id;
        this.runs = [
          { id: run.id, periodEnd: run.periodEnd, status: run.status },
          ...this.runs.filter(item => item.id !== run.id),
        ].sort((a, b) => b.periodEnd.localeCompare(a.periodEnd));
        this.saving = false;
        this.notifications.success(`Consolidation run for ${run.periodStart}–${run.periodEnd} created.`);
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not create the consolidation run.'));
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  selectRun(runId: number | string): void {
    const id = Number(runId);
    if (!this.selectedGroupId || !this.runs.some(run => run.id === id)) return;
    this.formValidation.clear();
    this.selectedRunId = id;
    this.currentRun = null;
    this.error = '';
    this.saving = true;
    this.service.getRun(this.selectedGroupId, id).subscribe({
      next: run => {
        this.currentRun = run;
        this.eliminationLines = run.eliminations;
        this.saving = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not load the consolidation run.'));
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  addEliminationLine(): void {
    this.formValidation.clear();
    this.eliminationLines = [...this.eliminationLines, {
      accountCode: '',
      accountName: '',
      debit: 0,
      credit: 0,
      description: null,
    }];
  }

  removeEliminationLine(index: number): void {
    this.formValidation.clear();
    this.eliminationLines = this.eliminationLines.filter((_, lineIndex) => lineIndex !== index);
  }

  saveEliminations(): void {
    if (!this.selectedGroupId || !this.currentRun || this.currentRun.status !== 'Draft') return;
    this.formValidation.clear();
    this.error = '';
    const indexedLines = this.eliminationLines.map((line, index) => ({ line, index }));
    const activeLines = indexedLines.filter(({ line }) =>
      line.accountCode.trim() || line.accountName.trim() || line.description?.trim() ||
      Number(line.debit) !== 0 || Number(line.credit) !== 0);
    const errors: FormValidationErrors = {};
    if (activeLines.length > 500) errors['lines'] = ['Enter no more than 500 elimination lines.'];
    for (const { line, index } of activeLines) {
      const code = line.accountCode.trim();
      const name = line.accountName.trim();
      const description = line.description?.trim() ?? '';
      const debit = Number(line.debit);
      const credit = Number(line.credit);
      if (!code || code.length > 40) {
        errors[`elim-code-${index}`] = ['Enter an account code of 1 to 40 characters.'];
      }
      if (!name || name.length > 160) {
        errors[`elim-name-${index}`] = ['Enter an account name of 1 to 160 characters.'];
      }
      if (description.length > 200) {
        errors[`elim-description-${index}`] = ['Description must be 200 characters or fewer.'];
      }
      if (!Number.isFinite(debit) || debit < 0 || debit > 99_999_999_999_999.999999) {
        errors[`elim-debit-${index}`] = ['Enter a debit from 0 to the supported maximum.'];
      }
      if (!Number.isFinite(credit) || credit < 0 || credit > 99_999_999_999_999.999999) {
        errors[`elim-credit-${index}`] = ['Enter a credit from 0 to the supported maximum.'];
      }
      if (Number.isFinite(debit) && Number.isFinite(credit) && debit >= 0 && credit >= 0 &&
        (debit > 0) === (credit > 0)) {
        errors[`elim-debit-${index}`] = ['Enter a positive debit or credit, but not both.'];
        errors[`elim-credit-${index}`] = ['Enter a positive debit or credit, but not both.'];
      }
    }
    if (Object.keys(errors).length) {
      this.formValidation.setErrors(errors);
      this.changeDetector.markForCheck();
      return;
    }
    const lines = activeLines.map(({ line }) => line);
    const debitTotal = lines.reduce((sum, line) => sum + Number(line.debit), 0);
    const creditTotal = lines.reduce((sum, line) => sum + Number(line.credit), 0);
    if (Math.abs(debitTotal - creditTotal) > 0.000001) {
      this.formValidation.setErrors({
        lines: ['Intercompany elimination debits and credits must balance.'],
      });
      this.changeDetector.markForCheck();
      return;
    }
    this.saving = true;
    this.error = '';
    this.service.saveEliminations(this.selectedGroupId, this.currentRun.id, lines).subscribe({
      next: () => {
        this.notifications.success('Intercompany eliminations saved.');
        this.selectRun(this.currentRun!.id);
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not save intercompany eliminations.'));
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  onPeriodChanged(): void {
    this.formValidation.clearField('period');
    this.formValidation.clearField('periodStart');
    this.formValidation.clearField('periodEnd');
  }

  onTranslationRateChanged(): void {
    this.formValidation.clearField('translationRates');
  }

  onEliminationLineChanged(): void {
    this.formValidation.clearField('lines');
  }

  finalizeRun(): void {
    if (!this.selectedGroupId || !this.currentRun || this.currentRun.status !== 'Draft') return;
    this.saving = true;
    this.error = '';
    this.service.finalizeRun(this.selectedGroupId, this.currentRun.id).subscribe({
      next: () => {
        this.notifications.success('Consolidation run finalized.');
        this.selectRun(this.currentRun!.id);
      },
      error: error => {
        this.error = '';
        this.notifications.error(errorMessage(error, 'Could not finalize the consolidation run.'));
        this.saving = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  private applyRouteSelection(): void {
    if (!this.setupLoaded || this.routeView !== 'index') return;
    const targetGroup = this.routeGroupId === null
      ? this.groups[0]
      : this.groups.find(group => group.id === this.routeGroupId);
    if (this.routeGroupId !== null && !targetGroup) {
      this.error = 'The selected consolidation group is no longer available.';
      this.changeDetector.markForCheck();
      return;
    }
    if (!targetGroup) return;
    if (this.selectedGroupId !== targetGroup.id) {
      this.selectGroup(targetGroup.id);
      return;
    }
    if (this.routeRunId !== null &&
      this.runs.some(run => run.id === this.routeRunId) &&
      this.selectedRunId !== this.routeRunId) {
      this.selectRun(this.routeRunId);
    }
  }
}

function positiveId(value: string | null): number | null {
  if (!value || !/^[1-9]\d*$/.test(value)) return null;
  const parsed = Number(value);
  return Number.isSafeInteger(parsed) ? parsed : null;
}

function isValidDate(value: string): boolean {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const date = new Date(`${value}T00:00:00.000Z`);
  return Number.isFinite(date.getTime()) && date.toISOString().slice(0, 10) === value;
}
