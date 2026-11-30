import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectorRef, Component, OnInit, inject } from '@angular/core';
import { forkJoin } from 'rxjs';
import { ApiService } from '../../../core/api.service';
import { AuthService } from '../../../core/auth.service';
import { Choice, Field } from '../../../shared/models/shared.models';
import { RecordFormComponent } from '../../../shared/components/record-form/record-form.component';
import { FormValidationErrors, FormValidationService } from '../../../shared/services/form-validation.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { errorMessage } from '../../../shared/utils/page-utils';
import { AccountingPeriodOption, OptionDataService } from '../../../shared/data/option-data.service';

type SettingKey = keyof PosRegisterSettings;

interface PosRegisterSettings extends Record<string, number | null> {
  warehouseId: number | null;
  journalId: number | null;
  accountingPeriodId: number | null;
  revenueAccountId: number | null;
  receivableAccountId: number | null;
  settlementAccountId: number | null;
  cardSettlementAccountId: number | null;
  bankTransferSettlementAccountId: number | null;
  mobileWalletSettlementAccountId: number | null;
  otherSettlementAccountId: number | null;
  taxCodeId: number | null;
  taxAccountId: number | null;
  inventoryAccountId: number | null;
  costOfGoodsSoldAccountId: number | null;
  loyaltyLiabilityAccountId: number | null;
  loyaltyExpenseAccountId: number | null;
}

const EMPTY_SETTINGS: PosRegisterSettings = {
  warehouseId: null,
  journalId: null,
  accountingPeriodId: null,
  revenueAccountId: null,
  receivableAccountId: null,
  settlementAccountId: null,
  cardSettlementAccountId: null,
  bankTransferSettlementAccountId: null,
  mobileWalletSettlementAccountId: null,
  otherSettlementAccountId: null,
  taxCodeId: null,
  taxAccountId: null,
  inventoryAccountId: null,
  costOfGoodsSoldAccountId: null,
  loyaltyLiabilityAccountId: null,
  loyaltyExpenseAccountId: null,
};

@Component({
  selector: 'app-pos-register-settings-page',
  imports: [RecordFormComponent],
  templateUrl: './pos-register-settings.page.html',
})
export class PosRegisterSettingsPageComponent implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly optionData = inject(OptionDataService);
  private readonly formValidation = inject(FormValidationService);
  private readonly notifications = inject(NotificationService);
  private readonly changeDetector = inject(ChangeDetectorRef);

  settings: PosRegisterSettings = { ...EMPTY_SETTINGS };
  private savedSettings: PosRegisterSettings = { ...EMPTY_SETTINGS };
  warehouses: Choice[] = [];
  journals: Choice[] = [];
  periods: AccountingPeriodOption[] = [];
  revenueAccounts: Choice[] = [];
  assetAccounts: Choice[] = [];
  liabilityAccounts: Choice[] = [];
  expenseAccounts: Choice[] = [];
  taxCodes: Choice[] = [];
  loading = true;
  saving = false;
  error = '';

  ngOnInit(): void {
    this.loadSettings();
  }

  get setupFields(): Field[] {
    return [
      { key: 'warehouseId', label: 'Stock location', type: 'select', required: true, options: this.warehouses },
      { key: 'journalId', label: 'Sales journal', type: 'select', required: true, options: this.journals },
      {
        key: 'accountingPeriodId',
        label: 'Open accounting period',
        type: 'select',
        required: true,
        options: this.periods.filter(period => period.status === 'Open'),
      },
      { key: 'revenueAccountId', label: 'Sales revenue', type: 'select', required: true, options: this.revenueAccounts },
      { key: 'receivableAccountId', label: 'Receivables', type: 'select', required: true, options: this.assetAccounts },
      { key: 'settlementAccountId', label: 'Cash settlement', type: 'select', required: true, options: this.assetAccounts },
      { key: 'cardSettlementAccountId', label: 'Card settlement', type: 'select', required: true, options: this.assetAccounts },
      {
        key: 'bankTransferSettlementAccountId',
        label: 'Bank transfer settlement',
        type: 'select',
        required: true,
        options: this.assetAccounts,
      },
      {
        key: 'mobileWalletSettlementAccountId',
        label: 'Mobile wallet settlement',
        type: 'select',
        required: true,
        options: this.assetAccounts,
      },
      { key: 'otherSettlementAccountId', label: 'Other settlement', type: 'select', required: true, options: this.assetAccounts },
      { key: 'inventoryAccountId', label: 'Inventory asset', type: 'select', required: true, options: this.assetAccounts },
      {
        key: 'costOfGoodsSoldAccountId',
        label: 'Cost of goods sold',
        type: 'select',
        required: true,
        options: this.expenseAccounts,
      },
      {
        key: 'loyaltyLiabilityAccountId',
        label: 'Loyalty points liability',
        type: 'select',
        required: true,
        options: this.liabilityAccounts,
      },
      {
        key: 'loyaltyExpenseAccountId',
        label: 'Loyalty rewards expense',
        type: 'select',
        required: true,
        options: this.expenseAccounts,
      },
      {
        key: 'taxCodeId',
        label: 'Sales tax code',
        type: 'select',
        options: this.taxCodes,
        emptyOptionLabel: 'No tax',
      },
      ...(this.settings.taxCodeId !== null
        ? [{
            key: 'taxAccountId' as const,
            label: 'Tax liability account',
            type: 'select' as const,
            required: true,
            options: this.liabilityAccounts,
          }]
        : []),
    ];
  }

  get periodError(): string {
    const period = this.periods.find(option => option.value === this.settings.accountingPeriodId);
    if (!period || period.status !== 'Open') return 'Select an open period that includes today.';
    const today = localDate();
    return period.startsOn.slice(0, 10) <= today && period.endsOn.slice(0, 10) >= today
      ? ''
      : 'The selected accounting period does not include today.';
  }

  get setupComplete(): boolean {
    const required: Array<[SettingKey, Choice[]]> = [
      ['warehouseId', this.warehouses],
      ['journalId', this.journals],
      ['accountingPeriodId', this.periods],
      ['revenueAccountId', this.revenueAccounts],
      ['receivableAccountId', this.assetAccounts],
      ['settlementAccountId', this.assetAccounts],
      ['cardSettlementAccountId', this.assetAccounts],
      ['bankTransferSettlementAccountId', this.assetAccounts],
      ['mobileWalletSettlementAccountId', this.assetAccounts],
      ['otherSettlementAccountId', this.assetAccounts],
      ['inventoryAccountId', this.assetAccounts],
      ['costOfGoodsSoldAccountId', this.expenseAccounts],
      ['loyaltyLiabilityAccountId', this.liabilityAccounts],
      ['loyaltyExpenseAccountId', this.expenseAccounts],
    ];
    const allSelected = required.every(([key, options]) =>
      Number.isSafeInteger(this.settings[key]) &&
      options.some(option => option.value === this.settings[key]),
    );
    const taxSelected = this.settings.taxCodeId === null
      ? this.settings.taxAccountId === null
      : this.taxCodes.some(option => option.value === this.settings.taxCodeId) &&
        this.liabilityAccounts.some(option => option.value === this.settings.taxAccountId);
    return allSelected && !this.periodError && taxSelected;
  }

  setFormValue(key: string, value: unknown): void {
    const field = this.setupFields.find(candidate => candidate.key === key);
    if (!field) {
      this.error = 'Could not identify the register setting to update.';
      return;
    }
    if (value !== null && (typeof value !== 'number' || !Number.isSafeInteger(value) || value <= 0)) {
      this.error = `Choose a valid ${field.label.toLowerCase()}.`;
      return;
    }

    this.settings = {
      ...this.settings,
      [field.key]: value,
      ...(field.key === 'taxCodeId' && value === null ? { taxAccountId: null } : {}),
    };
    if (field.key === 'taxCodeId' && value === null) this.formValidation.clearField('taxAccountId');
    this.error = '';
  }

  cancelSettings(): void {
    this.settings = { ...this.savedSettings };
    this.formValidation.clear();
    this.error = '';
  }

  saveSettings(): void {
    if (!this.auth.isAdministrator()) {
      this.notifications.error('Only company administrators can save POS register settings.');
      return;
    }
    if (!this.setupComplete) {
      this.error = this.periodError || 'Complete all required register settings before saving.';
      return;
    }

    this.formValidation.clear();
    this.error = '';
    this.saving = true;
    this.api.put<PosRegisterSettings>('pos/settings', this.settings).subscribe({
      next: settings => {
        this.settings = settings;
        this.savedSettings = { ...settings };
        this.saving = false;
        this.notifications.success('POS register settings saved.');
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.saving = false;
        const validationErrors = serverValidationErrors(error);
        if (Object.keys(validationErrors).length) {
          this.formValidation.setErrors(validationErrors);
          const unmatchedMessages = Object.values(this.formValidation.unmatchedErrors()).flat();
          if (unmatchedMessages.length) {
            this.error = unmatchedMessages.join(' ');
            this.notifications.error(this.error);
          }
        } else {
          this.error = errorMessage(error, 'Could not save POS register settings.')
            || 'Could not save POS register settings.';
          this.notifications.error(this.error);
        }
        this.changeDetector.markForCheck();
      },
    });
  }

  private loadSettings(): void {
    if (!this.auth.companyId()) {
      this.loading = false;
      this.error = 'Select an active company before loading POS register settings.';
      return;
    }

    this.loading = true;
    this.error = '';
    this.formValidation.clear();
    forkJoin({
      settings: this.api.get<PosRegisterSettings>('pos/settings'),
      warehouses: this.optionData.getOptions('warehouses'),
      journals: this.optionData.getOptions('journals'),
      periods: this.optionData.getAccountingPeriodOptions(),
      revenueAccounts: this.optionData.getAccountOptionsByType('Revenue'),
      assetAccounts: this.optionData.getAccountOptionsByType('Asset'),
      liabilityAccounts: this.optionData.getAccountOptionsByType('Liability'),
      expenseAccounts: this.optionData.getAccountOptionsByType('Expense'),
      taxCodes: this.optionData.getOptions('taxCodes'),
    }).subscribe({
      next: result => {
        this.settings = { ...EMPTY_SETTINGS, ...result.settings };
        this.savedSettings = { ...this.settings };
        this.warehouses = result.warehouses;
        this.journals = result.journals;
        this.periods = result.periods;
        this.revenueAccounts = result.revenueAccounts;
        this.assetAccounts = result.assetAccounts;
        this.liabilityAccounts = result.liabilityAccounts;
        this.expenseAccounts = result.expenseAccounts;
        this.taxCodes = result.taxCodes;
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.loading = false;
        this.error = errorMessage(error, 'Could not load POS register settings and options.')
          || 'Could not load POS register settings and options.';
        this.notifications.error(this.error);
        this.changeDetector.markForCheck();
      },
    });
  }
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

function localDate(): string {
  const date = new Date();
  return new Date(date.getTime() - date.getTimezoneOffset() * 60_000).toISOString().slice(0, 10);
}
