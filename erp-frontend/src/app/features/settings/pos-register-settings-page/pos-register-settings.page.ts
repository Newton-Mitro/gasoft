import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectorRef, Component, OnDestroy, OnInit, inject } from '@angular/core';
import { forkJoin } from 'rxjs';
import { ApiService } from '../../../core/api.service';
import { AuthService } from '../../../core/auth.service';
import { Choice, Field } from '../../../shared/models/shared.models';
import { FormValidationErrors, FormValidationService } from '../../../shared/services/form-validation.service';
import { NotificationService } from '../../../shared/services/notification.service';
import { errorMessage } from '../../../shared/utils/page-utils';
import { AccountingPeriodOption, OptionDataService } from '../../../shared/data/option-data.service';

type TaxAccountMapping = { taxCodeId: number; accountId: number };
type SettingKey = Extract<keyof PosRegisterSettings, string>;

interface PosRegisterSettings extends Record<string, number | null | TaxAccountMapping[]> {
  warehouseId: number | null;
  journalId: number | null;
  accountingPeriodId: number | null;
  revenueAccountId: number | null;
  shippingRevenueAccountId: number | null;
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
  taxAccounts: TaxAccountMapping[];
}

interface SettingSection {
  id: string;
  title: string;
  description: string;
  icon: string;
  fields: Field[];
}

const EMPTY_SETTINGS: PosRegisterSettings = {
  warehouseId: null,
  journalId: null,
  accountingPeriodId: null,
  revenueAccountId: null,
  shippingRevenueAccountId: null,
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
  taxAccounts: [],
};

@Component({
  selector: 'app-pos-register-settings-page',
  templateUrl: './pos-register-settings.page.html',
  styleUrl: './pos-register-settings.page.css',
})
export class PosRegisterSettingsPageComponent implements OnDestroy, OnInit {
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
  private readonly unregisterValidationFields: Array<() => void> = [];

  ngOnInit(): void {
    this.loadSettings();
  }

  ngOnDestroy(): void {
    this.unregisterValidationFields.forEach(unregister => unregister());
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
      {
        key: 'shippingRevenueAccountId',
        label: 'Shipping & delivery revenue',
        type: 'select',
        required: true,
        options: this.revenueAccounts,
      },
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

  get setupSections(): SettingSection[] {
    const fields = new Map(this.setupFields.map(field => [field.key, field]));
    const pick = (...keys: SettingKey[]): Field[] =>
      keys.flatMap(key => {
        const field = fields.get(key);
        return field ? [field] : [];
      });

    return [
      {
        id: 'register-workflow',
        title: 'Register & workflow',
        description: 'Choose the stock location and accounting window used by counter sales.',
        icon: 'fa-cash-register',
        fields: pick('warehouseId', 'journalId', 'accountingPeriodId'),
      },
      {
        id: 'ledger-accounts',
        title: 'Sales & inventory accounts',
        description: 'Set where product sales, shipping, receivables, stock and cost of goods sold are posted.',
        icon: 'fa-book-open',
        fields: pick(
          'revenueAccountId',
          'shippingRevenueAccountId',
          'receivableAccountId',
          'inventoryAccountId',
          'costOfGoodsSoldAccountId',
        ),
      },
      {
        id: 'payment-accounts',
        title: 'Payment settlement',
        description: 'Map each tender type to the asset account that receives the funds.',
        icon: 'fa-credit-card',
        fields: pick(
          'settlementAccountId',
          'cardSettlementAccountId',
          'bankTransferSettlementAccountId',
          'mobileWalletSettlementAccountId',
          'otherSettlementAccountId',
        ),
      },
      {
        id: 'loyalty-accounts',
        title: 'Loyalty rewards',
        description: 'Track outstanding points and the expense recognized when rewards are redeemed.',
        icon: 'fa-award',
        fields: pick('loyaltyLiabilityAccountId', 'loyaltyExpenseAccountId'),
      },
      {
        id: 'tax-defaults',
        title: 'Tax defaults',
        description: 'Set an optional default tax code. Destination-based taxes use the component mappings below.',
        icon: 'fa-percent',
        fields: pick('taxCodeId', 'taxAccountId'),
      },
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
      ['shippingRevenueAccountId', this.revenueAccounts],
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
    const normalizedValue = typeof value === 'string'
      ? value.trim() === '' ? null : Number(value)
      : value;
    if (normalizedValue !== null &&
      (typeof normalizedValue !== 'number' || !Number.isSafeInteger(normalizedValue) || normalizedValue <= 0)) {
      this.error = `Choose a valid ${field.label.toLowerCase()}.`;
      return;
    }

    this.settings = {
      ...this.settings,
      [field.key]: normalizedValue,
      ...(field.key === 'taxCodeId' && normalizedValue === null ? { taxAccountId: null } : {}),
    };
    this.formValidation.clearField(field.key);
    if (field.key === 'taxCodeId' && normalizedValue === null) this.formValidation.clearField('taxAccountId');
    this.error = '';
  }

  settingValue(key: string): number | null {
    const value = this.settings[key];
    return typeof value === 'number' ? value : null;
  }

  isSelected(optionValue: Choice['value'], key: string): boolean {
    return this.settingValue(key) !== null && Number(optionValue) === this.settingValue(key);
  }

  fieldError(key: string): string {
    return this.formValidation.messagesFor(key).join(' ');
  }

  onFieldChange(key: string, event: Event): void {
    if (!(event.target instanceof HTMLSelectElement)) {
      this.error = 'Could not identify the register setting to update.';
      return;
    }
    this.setFormValue(key, event.target.value);
  }

  taxAccountFor(taxCodeId: string | number): number | null {
    const id = Number(taxCodeId);
    return this.settings.taxAccounts.find(mapping => mapping.taxCodeId === id)?.accountId ?? null;
  }

  get mappedTaxAccountCount(): number {
    return this.taxCodes.filter(code => this.taxAccountFor(code.value) !== null).length;
  }

  isTaxAccountSelected(accountId: Choice['value'], taxCodeId: string | number): boolean {
    return Number(accountId) === this.taxAccountFor(taxCodeId);
  }

  setTaxAccount(taxCodeId: string | number, event: Event): void {
    const id = Number(taxCodeId);
    const rawValue = (event.target as HTMLSelectElement).value;
    if (!Number.isSafeInteger(id) || id <= 0) {
      this.error = 'Could not identify the selected tax code.';
      return;
    }

    const mappings = this.settings.taxAccounts.filter(mapping => mapping.taxCodeId !== id);
    if (rawValue !== '') {
      const accountId = Number(rawValue);
      if (!Number.isSafeInteger(accountId) || accountId <= 0 ||
        !this.liabilityAccounts.some(account => account.value === accountId)) {
        this.error = 'Choose a valid liability account for this tax component.';
        return;
      }
      mappings.push({ taxCodeId: id, accountId });
    }
    this.settings = { ...this.settings, taxAccounts: mappings };
    const index = this.taxCodes.findIndex(code => Number(code.value) === id);
    if (index >= 0) this.formValidation.clearField(`taxAccounts[${index}].accountId`);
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
        this.registerValidationFields();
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

  private registerValidationFields(): void {
    this.unregisterValidationFields.splice(0).forEach(unregister => unregister());
    const keys = [
      'warehouseId',
      'journalId',
      'accountingPeriodId',
      'revenueAccountId',
      'shippingRevenueAccountId',
      'receivableAccountId',
      'settlementAccountId',
      'cardSettlementAccountId',
      'bankTransferSettlementAccountId',
      'mobileWalletSettlementAccountId',
      'otherSettlementAccountId',
      'inventoryAccountId',
      'costOfGoodsSoldAccountId',
      'loyaltyLiabilityAccountId',
      'loyaltyExpenseAccountId',
      'taxCodeId',
      'taxAccountId',
      ...this.taxCodes.map((_, index) => `taxAccounts[${index}].accountId`),
    ];
    keys.forEach(key => this.unregisterValidationFields.push(this.formValidation.registerField(key)));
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
