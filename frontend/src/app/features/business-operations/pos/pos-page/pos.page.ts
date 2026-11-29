import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectorRef, Component, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { forkJoin } from 'rxjs';
import { ApiService } from '../../../../core/api.service';
import { AuthService } from '../../../../core/auth.service';
import { InventoryBalanceService } from '../../../inventory/balances/inventory-balance.service';
import { InventoryBalance } from '../../../inventory/balances/inventory-balance.model';
import { Item } from '../../../inventory/items/item.model';
import { ItemService } from '../../../inventory/items/item.service';
import { Choice } from '../../../../shared/models/shared.models';
import { FieldValidationDirective } from '../../../../shared/directives/field-validation.directive';
import { SearchableSelectDirective } from '../../../../shared/directives/searchable-select.directive';
import {
  FormValidationErrors,
  FormValidationService,
} from '../../../../shared/services/form-validation.service';
import {
  AccountingPeriodOption,
  OptionDataService,
} from '../../../../shared/data/option-data.service';
import { NotificationService } from '../../../../shared/services/notification.service';
import { errorMessage } from '../../../../shared/utils/page-utils';
import { Party } from '../../parties/party.model';
import { PartyService } from '../../parties/party.service';
import {
  PosPaymentTender,
  PosSalePayload,
  PosSaleQuote,
  PosSaleQuotePayload,
  PosSaleResult,
  PosSettings,
} from '../pos.model';
import { PosService } from '../pos.service';

type PosPaymentMethod = PosPaymentTender['method'];
type PosTenderForm = PosPaymentTender;

interface CompanyOption {
  id: number;
  functionalCurrencyCode: string;
  legalName: string;
}

interface CartLine {
  item: Item;
  quantity: number;
  unitPrice: number | null;
}

@Component({
  selector: 'app-pos-page',
  imports: [FormsModule, FieldValidationDirective, SearchableSelectDirective, NgTemplateOutlet],
  templateUrl: './pos.page.html',
  styleUrl: './pos.page.css',
})
export class PosPageComponent implements OnInit {
  readonly notifications = inject(NotificationService);
  private readonly formValidation = inject(FormValidationService);
  readonly title = 'Point of sale';
  items: Item[] = [];
  customers: Party[] = [];
  walkInCustomer: Party | null = null;
  balances: InventoryBalance[] = [];
  options: Record<string, Choice[]> = {};
  accountingPeriods: AccountingPeriodOption[] = [];
  cart: CartLine[] = [];
  search = '';
  loading = true;
  saving = false;
  savingSettings = false;
  activeTab: 'checkout' | 'setup' = 'setup';
  error = '';
  setupError = '';
  functionalCurrencyCode = '';
  companyName = '';
  lastSale: PosSaleResult | null = null;
  partyId: number | null = null;
  warehouseId: number | null = null;
  journalId: number | null = null;
  accountingPeriodId: number | null = null;
  revenueAccountId: number | null = null;
  receivableAccountId: number | null = null;
  taxCodeId: number | null = null;
  taxAccountId: number | null = null;
  settlementAccountId: number | null = null;
  inventoryAccountId: number | null = null;
  costOfGoodsSoldAccountId: number | null = null;
  cardSettlementAccountId: number | null = null;
  bankTransferSettlementAccountId: number | null = null;
  mobileWalletSettlementAccountId: number | null = null;
  otherSettlementAccountId: number | null = null;
  loyaltyLiabilityAccountId: number | null = null;
  loyaltyExpenseAccountId: number | null = null;
  discountType: 'None' | 'Percentage' | 'Fixed' = 'None';
  discountValue = 0;
  pointsToRedeem = 0;
  checkoutStep: 1 | 2 | 3 = 1;
  quote: PosSaleQuote | null = null;
  quoteLoading = false;
  tenders: PosTenderForm[] = [];
  readonly paymentMethods: PosPaymentMethod[] = [
    'Cash',
    'Card',
    'Bank transfer',
    'Mobile wallet',
    'Other',
  ];
  private savedSettings: PosSettings | null = null;
  private quoteRequestId = 0;

  constructor(
    private readonly api: ApiService,
    readonly auth: AuthService,
    private readonly itemsApi: ItemService,
    private readonly balancesApi: InventoryBalanceService,
    private readonly partiesApi: PartyService,
    private readonly optionData: OptionDataService,
    private readonly pos: PosService,
    private readonly changeDetector: ChangeDetectorRef,
  ) {}

  ngOnInit(): void {
    const companyId = this.auth.companyId();
    if (!companyId) {
      this.loading = false;
      this.error = 'Choose a company before opening the point of sale.';
      return;
    }

    forkJoin({
      items: this.itemsApi.getAll(),
      balances: this.balancesApi.getAll(),
      parties: this.partiesApi.getAll(),
      walkInCustomer: this.partiesApi.getWalkInCustomer(),
      companies: this.api.get<CompanyOption[]>('/api/v1/tenant/companies', false),
      warehouses: this.optionData.getOptions('warehouses'),
      journals: this.optionData.getOptions('journals'),
      periods: this.optionData.getAccountingPeriodOptions(),
      revenueAccounts: this.optionData.getAccountOptionsByType('Revenue'),
      assetAccounts: this.optionData.getAccountOptionsByType('Asset'),
      taxAccounts: this.optionData.getAccountOptionsByType('Liability'),
      expenseAccounts: this.optionData.getAccountOptionsByType('Expense'),
      taxCodes: this.optionData.getOptions('taxCodes'),
      posSettings: this.pos.getSettings(),
    }).subscribe({
      next: (result) => {
        this.items = result.items;
        this.balances = result.balances;
        this.walkInCustomer = result.walkInCustomer;
        this.customers = result.parties.filter(
          (party) => party.isCustomer && party.id !== this.walkInCustomer?.id,
        );
        const company = result.companies.find((option) => option.id === companyId);
        if (!company) {
          this.error = 'The selected company could not be found.';
          this.loading = false;
          this.changeDetector.markForCheck();
          return;
        }
        this.functionalCurrencyCode = company.functionalCurrencyCode;
        this.companyName = company.legalName;
        this.options = {
          warehouses: result.warehouses,
          journals: result.journals,
          periods: result.periods.filter((period) => period.status === 'Open'),
          revenueAccounts: result.revenueAccounts,
          assetAccounts: result.assetAccounts,
          taxAccounts: result.taxAccounts,
          expenseAccounts: result.expenseAccounts,
          taxCodes: result.taxCodes,
        };
        this.accountingPeriods = result.periods;
        this.setSetupValues(result.posSettings);
        this.activeTab = this.setupComplete ? 'checkout' : 'setup';
        this.savedSettings = this.currentSettings();
        this.loading = false;
        this.changeDetector.markForCheck();
      },
      error: (error) => {
        this.loading = false;
        this.error = errorMessage(error, 'Could not load POS setup data.');
        this.changeDetector.markForCheck();
      },
    });
  }

  get filteredItems(): Item[] {
    const query = this.search.trim().toLocaleLowerCase();
    return this.items
      .filter(
        (item) =>
          !query ||
          item.sku.toLocaleLowerCase().includes(query) ||
          item.name.toLocaleLowerCase().includes(query),
      )
      .slice(0, 60);
  }

  get subtotal(): number {
    return this.cart.reduce((total, line) => total + line.quantity * (line.unitPrice ?? 0), 0);
  }

  get setupComplete(): boolean {
    return (
      this.hasOption('warehouses', this.warehouseId) &&
      this.hasOption('journals', this.journalId) &&
      this.hasOption('periods', this.accountingPeriodId) &&
      this.isSelectedAccountingPeriodValid &&
      this.hasOption('revenueAccounts', this.revenueAccountId) &&
      this.hasOption('assetAccounts', this.receivableAccountId) &&
      this.hasOption('assetAccounts', this.settlementAccountId) &&
      this.hasOption('assetAccounts', this.cardSettlementAccountId) &&
      this.hasOption('assetAccounts', this.bankTransferSettlementAccountId) &&
      this.hasOption('assetAccounts', this.mobileWalletSettlementAccountId) &&
      this.hasOption('assetAccounts', this.otherSettlementAccountId) &&
      this.hasOption('assetAccounts', this.inventoryAccountId) &&
      this.hasOption('expenseAccounts', this.costOfGoodsSoldAccountId) &&
      this.hasOption('taxAccounts', this.loyaltyLiabilityAccountId) &&
      this.hasOption('expenseAccounts', this.loyaltyExpenseAccountId) &&
      (this.taxCodeId === null ||
        (this.hasOption('taxCodes', this.taxCodeId) &&
          this.hasOption('taxAccounts', this.taxAccountId)))
    );
  }

  get hasUnsavedSettings(): boolean {
    return this.savedSettings !== null &&
      JSON.stringify(this.currentSettings()) !== JSON.stringify(this.savedSettings);
  }

  get isSelectedAccountingPeriodValid(): boolean {
    const period = this.accountingPeriods.find(
      (option) => option.value === this.accountingPeriodId,
    );
    const saleDate = localDate();
    return !!period &&
      period.status === 'Open' &&
      period.startsOn.slice(0, 10) <= saleDate &&
      period.endsOn.slice(0, 10) >= saleDate;
  }

  get accountingPeriodSelectionError(): string {
    const saleDate = localDate();
    if (this.accountingPeriodId === null) {
      const currentPeriodExists = this.accountingPeriods.some(
        (period) =>
          period.status === 'Open' &&
          period.startsOn.slice(0, 10) <= saleDate &&
          period.endsOn.slice(0, 10) >= saleDate,
      );
      return currentPeriodExists
        ? ''
        : 'No open accounting period includes today’s sale date.';
    }
    return this.isSelectedAccountingPeriodValid
      ? ''
      : 'The selected open accounting period does not include today’s sale date. Choose the period that contains today.';
  }

  get canCheckout(): boolean {
    return (
      this.cart.length > 0 &&
      this.setupComplete &&
      this.hasCustomerSelection(this.partyId) &&
      this.cart.every(
        (line) =>
          Number.isFinite(Number(line.quantity)) &&
          Number(line.quantity) > 0 &&
          Number(line.quantity) <= this.availableQuantity(line.item.id) &&
          this.hasSellingPrice(line.item) &&
          line.unitPrice !== null &&
          Number.isFinite(Number(line.unitPrice)) &&
          Number(line.unitPrice) >= 0,
      )
    );
  }

  get canCompleteSale(): boolean {
    if (!this.quote || this.saving) return false;
    const due = Number(this.quote.amountDue);
    const tenderTotal = this.tenders.reduce((total, tender) => total + Number(tender.amount), 0);
    return Number.isFinite(due) &&
      new Set(this.tenders.map((tender) => tender.method)).size === this.tenders.length &&
      this.tenders.every((tender) =>
        Number.isFinite(Number(tender.amount)) &&
        Number(tender.amount) > 0 &&
        this.hasOption('assetAccounts', tender.settlementAccountId),
      ) &&
      Math.abs(tenderTotal - due) < 0.000001;
  }

  isPositiveAmount(value: number | string): boolean {
    return Number(value) > 0;
  }

  isPaymentMethodUsed(method: PosPaymentMethod, index: number): boolean {
    return this.tenders.some((tender, tenderIndex) =>
      tenderIndex !== index && tender.method === method,
    );
  }

  onSetupChanged(): void {
    this.setupError = '';
    if (this.taxCodeId === null) this.taxAccountId = null;
    this.invalidateQuote();
  }

  saveCompanyDefaults(): void {
    if (!this.auth.isAdministrator()) {
      this.setupError = 'Only company administrators can save POS defaults.';
      return;
    }
    if (!this.setupComplete) {
      this.setupError = 'Complete all required POS selections before saving.';
      return;
    }
    if (this.savingSettings) return;

    this.savingSettings = true;
    this.setupError = '';
    this.pos.saveSettings(this.currentSettings()).subscribe({
      next: (settings) => {
        this.setSetupValues(settings);
        this.savedSettings = this.currentSettings();
        this.savingSettings = false;
        this.notifications.success('Company POS defaults saved.');
        this.changeDetector.markForCheck();
      },
      error: (error) => {
        this.setupError = errorMessage(error, 'Could not save company POS defaults.');
        this.savingSettings = false;
        this.changeDetector.markForCheck();
      },
    });
  }

  addItem(item: Item): void {
    if (item.unitSellingPrice === null) {
      this.notifications.error(`Set a selling price for ${item.name} in Inventory items before selling it.`);
      return;
    }
    if (item.sellingPriceCurrencyCode !== this.functionalCurrencyCode) {
      this.notifications.error(
        `Update the selling price for ${item.name} to the selected company's functional currency before selling it.`,
      );
      return;
    }

    const available = this.availableQuantity(item.id);
    if (available <= 0) {
      this.notifications.error(`${item.name} is out of stock in the selected warehouse.`);
      return;
    }

    const line = this.cart.find((candidate) => candidate.item.id === item.id);
    if (line && line.quantity + 1 > available) {
      this.notifications.error(
        `Only ${available} ${item.baseUnitCode} available for ${item.name}.`,
      );
      return;
    }
    if (line) line.quantity += 1;
    else this.cart = [...this.cart, { item, quantity: 1, unitPrice: item.unitSellingPrice }];
    this.formValidation.clear();
    this.lastSale = null;
    this.invalidateQuote();
    this.checkoutStep = 1;
  }

  adjustQuantity(itemId: number, change: number): void {
    const line = this.cart.find((candidate) => candidate.item.id === itemId);
    if (!line) return;
    const quantity = Number(line.quantity) + change;
    if (Number.isFinite(quantity) && quantity > 0) {
      line.quantity = quantity;
      const index = this.cart.indexOf(line);
      this.formValidation.clearField(`lines[${index}].quantity`);
      this.invalidateQuote();
      this.checkoutStep = 1;
    }
  }

  addFirstMatch(): void {
    const item = this.filteredItems[0];
    if (item) {
      this.addItem(item);
      this.search = '';
    }
  }

  removeItem(itemId: number): void {
    this.cart = this.cart.filter((line) => line.item.id !== itemId);
    this.formValidation.clear();
    this.invalidateQuote();
    this.checkoutStep = 1;
  }

  clearCart(): void {
    this.cart = [];
    this.formValidation.clear();
    this.invalidateQuote();
    this.checkoutStep = 1;
  }

  continueToPayment(): void {
    if (!this.cart.length || this.saving) return;
    this.formValidation.clearField('cart');
    this.error = '';
    this.checkoutStep = 2;
  }

  goToCheckoutStep(step: 1 | 2): void {
    if (this.saving || this.quoteLoading) return;
    this.checkoutStep = step;
    this.error = '';
  }

  onCartLineChanged(field: string): void {
    this.clearFieldError(field);
    this.invalidateQuote();
    this.checkoutStep = 1;
  }

  onCheckoutDetailsChanged(): void {
    this.invalidateQuote();
  }

  addTender(): void {
    const method = this.paymentMethods.find(
      (candidate) => !this.tenders.some((tender) => tender.method === candidate),
    );
    if (!method) return;
    this.tenders = [
      ...this.tenders,
      { method, amount: 0, settlementAccountId: this.accountForPaymentMethod(method) ?? 0 },
    ];
  }

  removeTender(index: number): void {
    this.tenders = this.tenders.filter((_, tenderIndex) => tenderIndex !== index);
  }

  onTenderMethodChanged(tender: PosTenderForm): void {
    tender.settlementAccountId = this.accountForPaymentMethod(tender.method) ?? 0;
  }

  accountForPaymentMethod(method: PosPaymentMethod): number | null {
    switch (method) {
      case 'Cash':
        return this.settlementAccountId;
      case 'Card':
        return this.cardSettlementAccountId;
      case 'Bank transfer':
        return this.bankTransferSettlementAccountId;
      case 'Mobile wallet':
        return this.mobileWalletSettlementAccountId;
      case 'Other':
        return this.otherSettlementAccountId;
    }
  }

  availableQuantity(itemId: number): number {
    return this.balances
      .filter(
        (balance) =>
          balance.itemId === itemId &&
          (this.warehouseId === null || balance.warehouseId === this.warehouseId),
      )
      .reduce((total, balance) => total + Number(balance.quantity), 0);
  }

  hasSellingPrice(item: Item): boolean {
    return (
      item.unitSellingPrice !== null &&
      item.sellingPriceCurrencyCode === this.functionalCurrencyCode
    );
  }

  formatMoney(value: number | string, currencyCode = this.functionalCurrencyCode): string {
    const amount = Number(value);
    if (!Number.isFinite(amount) || !currencyCode) return String(value);
    return new Intl.NumberFormat(undefined, {
      style: 'currency',
      currency: currencyCode,
    }).format(amount);
  }

  fieldMessages(field: string): string[] {
    return this.formValidation.messagesFor(field);
  }

  clearFieldError(field: string): void {
    this.formValidation.clearField(field);
  }

  reviewPayment(): void {
    this.formValidation.clear();
    const validationErrors = this.validateCheckout();
    this.formValidation.setErrors(validationErrors);
    if (Object.keys(validationErrors).length) {
      this.setStepForValidationErrors(validationErrors);
      return;
    }

    this.invalidateQuote();
    this.quoteLoading = true;
    this.error = '';
    const requestId = this.quoteRequestId;
    this.pos.quote(this.quotePayload()).subscribe({
      next: (quote) => {
        if (requestId !== this.quoteRequestId) return;
        this.quote = quote;
        const amountDue = Number(quote.amountDue);
        this.tenders = amountDue > 0
          ? [{
              method: 'Cash',
              amount: amountDue,
              settlementAccountId: this.settlementAccountId!,
            }]
          : [];
        this.quoteLoading = false;
        this.checkoutStep = 3;
        this.changeDetector.markForCheck();
      },
      error: (error) => {
        if (requestId !== this.quoteRequestId) return;
        this.quoteLoading = false;
        this.checkoutStep = 2;
        const details = errorMessage(error, 'Could not calculate the sale total.');
        const validationErrors = serverValidationErrors(error);
        if (Object.keys(validationErrors).length) {
          this.formValidation.setErrors(validationErrors);
          this.setStepForValidationErrors(validationErrors);
          this.error = Object.keys(this.formValidation.unmatchedErrors()).length ? details : '';
        } else {
          this.error = details;
        }
        this.changeDetector.markForCheck();
      },
    });
  }

  checkout(): void {
    this.formValidation.clear();
    const validationErrors = this.validateCheckout();
    this.formValidation.setErrors(validationErrors);
    if (Object.keys(validationErrors).length) {
      this.setStepForValidationErrors(validationErrors);
      return;
    }
    if (!this.quote) {
      this.checkoutStep = 2;
      this.reviewPayment();
      return;
    }
    if (!this.canCompleteSale) {
      this.error = 'Payment amounts must equal the amount due.';
      return;
    }

    const reference = createReference();
    const payload: PosSalePayload = {
      ...this.quotePayload(),
      invoiceNumber: `POS-${reference}`,
      paymentNumber: `POS-PAY-${reference}`,
      tenders: this.tenders,
      loyaltyLiabilityAccountId: this.loyaltyLiabilityAccountId!,
      loyaltyExpenseAccountId: this.loyaltyExpenseAccountId!,
      warehouseId: this.warehouseId!,
      journalId: this.journalId!,
      accountingPeriodId: this.accountingPeriodId!,
      receivableAccountId: this.receivableAccountId!,
      taxAccounts: this.taxCodeId
        ? [{ taxCodeId: this.taxCodeId, accountId: this.taxAccountId! }]
        : [],
      settlementAccountId: this.settlementAccountId!,
      inventoryAccountId: this.inventoryAccountId!,
      costOfGoodsSoldAccountId: this.costOfGoodsSoldAccountId!,
    };

    this.saving = true;
    this.error = '';
    this.formValidation.clear();
    this.pos.checkout(payload).subscribe({
      next: (result) => {
        this.lastSale = result;
        this.cart = [];
        this.search = '';
        this.discountType = 'None';
        this.discountValue = 0;
        this.pointsToRedeem = 0;
        this.invalidateQuote();
        this.checkoutStep = 1;
        this.saving = false;
        this.notifications.success(`Sale ${result.invoice.invoiceNumber} completed.`);
        this.balancesApi.getAll().subscribe({
          next: (balances) => {
            this.balances = balances;
            this.changeDetector.markForCheck();
          },
          error: (error) => {
            this.notifications.error(
              errorMessage(error, 'Sale completed, but stock balances could not be refreshed.'),
            );
            this.changeDetector.markForCheck();
          },
        });
        this.changeDetector.markForCheck();
      },
      error: (error) => {
        this.saving = false;
        const details = errorMessage(
          error,
          'The sale could not be completed. No sale records were committed.',
        );
        const validationErrors = serverValidationErrors(error);
        if (Object.keys(validationErrors).length) {
          this.formValidation.setErrors(validationErrors);
          this.error = Object.keys(this.formValidation.unmatchedErrors()).length ? details : '';
        } else {
          this.error = details;
        }
        this.changeDetector.markForCheck();
      },
    });
  }

  private quotePayload(): PosSaleQuotePayload {
    const taxCodeId = this.taxCodeId || null;
    return {
      partyId: this.partyId!,
      saleDate: localDate(),
      currencyCode: this.functionalCurrencyCode,
      exchangeRate: 1,
      lines: this.cart.map((line) => ({
        itemId: line.item.id,
        description: `${line.item.sku} · ${line.item.name}`,
        revenueAccountId: this.revenueAccountId!,
        taxCodeId,
        quantity: Number(line.quantity),
        unitPrice: Number(line.unitPrice),
      })),
      discountType: this.discountType,
      discountValue: this.discountType === 'None' ? 0 : Number(this.discountValue),
      pointsToRedeem: Number(this.pointsToRedeem),
    };
  }

  printReceipt(): void {
    window.print();
  }

  private invalidateQuote(): void {
    this.quoteRequestId += 1;
    this.quoteLoading = false;
    this.quote = null;
    this.tenders = [];
    if (this.checkoutStep === 3) this.checkoutStep = 2;
  }

  private setStepForValidationErrors(errors: FormValidationErrors): void {
    this.checkoutStep = Object.keys(errors).some(
      (field) => field === 'cart' || field.startsWith('lines['),
    )
      ? 1
      : 2;
  }

  private validateCheckout(): FormValidationErrors {
    const errors: FormValidationErrors = {};
    if (!this.hasCustomerSelection(this.partyId)) {
      errors['partyId'] = ['Select a customer.'];
    }
    if (!this.cart.length) errors['cart'] = ['Add at least one item to the sale.'];

    const requiredSelections: Array<[string, number | null, string, Choice[]]> = [
      ['warehouseId', this.warehouseId, 'Select a warehouse.', this.options['warehouses'] ?? []],
      ['journalId', this.journalId, 'Select a journal.', this.options['journals'] ?? []],
      [
        'accountingPeriodId',
        this.accountingPeriodId,
        'Select an open accounting period.',
        this.options['periods'] ?? [],
      ],
      [
        'revenueAccountId',
        this.revenueAccountId,
        'Select a sales revenue account.',
        this.options['revenueAccounts'] ?? [],
      ],
      [
        'receivableAccountId',
        this.receivableAccountId,
        'Select a receivable account.',
        this.options['assetAccounts'] ?? [],
      ],
      [
        'settlementAccountId',
        this.settlementAccountId,
        'Select a cash settlement account.',
        this.options['assetAccounts'] ?? [],
      ],
      [
        'cardSettlementAccountId',
        this.cardSettlementAccountId,
        'Select a card settlement account.',
        this.options['assetAccounts'] ?? [],
      ],
      [
        'bankTransferSettlementAccountId',
        this.bankTransferSettlementAccountId,
        'Select a bank transfer settlement account.',
        this.options['assetAccounts'] ?? [],
      ],
      [
        'mobileWalletSettlementAccountId',
        this.mobileWalletSettlementAccountId,
        'Select a mobile wallet settlement account.',
        this.options['assetAccounts'] ?? [],
      ],
      [
        'otherSettlementAccountId',
        this.otherSettlementAccountId,
        'Select an other-method settlement account.',
        this.options['assetAccounts'] ?? [],
      ],
      [
        'inventoryAccountId',
        this.inventoryAccountId,
        'Select an inventory asset account.',
        this.options['assetAccounts'] ?? [],
      ],
      [
        'costOfGoodsSoldAccountId',
        this.costOfGoodsSoldAccountId,
        'Select a cost of goods sold account.',
        this.options['expenseAccounts'] ?? [],
      ],
      [
        'loyaltyLiabilityAccountId',
        this.loyaltyLiabilityAccountId,
        'Select a loyalty points liability account.',
        this.options['taxAccounts'] ?? [],
      ],
      [
        'loyaltyExpenseAccountId',
        this.loyaltyExpenseAccountId,
        'Select a loyalty rewards expense account.',
        this.options['expenseAccounts'] ?? [],
      ],
    ];
    for (const [field, value, message, options] of requiredSelections) {
      if (!isPositiveId(value) || !options.some((option) => Number(option.value) === value)) {
        errors[field] = [message];
      }
    }
    if (this.accountingPeriodSelectionError) {
      errors['accountingPeriodId'] = [this.accountingPeriodSelectionError];
    }

    if (
      this.discountType === 'Percentage' &&
      (!Number.isFinite(Number(this.discountValue)) ||
        Number(this.discountValue) <= 0 ||
        Number(this.discountValue) >= 100)
    ) {
      errors['discountValue'] = ['Enter a percentage greater than zero and less than 100.'];
    } else if (
      this.discountType === 'Fixed' &&
      (!Number.isFinite(Number(this.discountValue)) ||
        Number(this.discountValue) <= 0 ||
        Number(this.discountValue) >= this.subtotal)
    ) {
      errors['discountValue'] = ['Enter a fixed discount greater than zero and less than the subtotal.'];
    }

    if (
      !Number.isSafeInteger(Number(this.pointsToRedeem)) ||
      Number(this.pointsToRedeem) < 0
    ) {
      errors['pointsToRedeem'] = ['Enter a whole number of points to redeem.'];
    }

    if (this.taxCodeId !== null) {
      if (
        !isPositiveId(this.taxCodeId) ||
        !(this.options['taxCodes'] ?? []).some((option) => Number(option.value) === this.taxCodeId)
      ) {
        errors['taxCodeId'] = ['Select a valid tax code.'];
      }
      if (
        !isPositiveId(this.taxAccountId) ||
        !(this.options['taxAccounts'] ?? []).some(
          (option) => Number(option.value) === this.taxAccountId,
        )
      ) {
        errors['taxAccountId'] = ['Select a tax liability account.'];
      }
    }

    this.cart.forEach((line, index) => {
      if (!Number.isFinite(Number(line.quantity)) || Number(line.quantity) <= 0) {
        errors[`lines[${index}].quantity`] = ['Quantity must be greater than zero.'];
      } else {
        const available = this.availableQuantity(line.item.id);
        if (Number(line.quantity) > available) {
          errors[`lines[${index}].quantity`] = [
            `Quantity cannot exceed the ${available} units available in the selected warehouse.`,
          ];
        }
      }
      if (
        line.item.unitSellingPrice === null ||
        line.item.sellingPriceCurrencyCode !== this.functionalCurrencyCode
      ) {
        errors[`lines[${index}].unitPrice`] = [
          'Configure a selling price in the selected company currency before checkout.',
        ];
      } else if (
        line.unitPrice === null ||
        !Number.isFinite(Number(line.unitPrice)) ||
        Number(line.unitPrice) < 0
      ) {
        errors[`lines[${index}].unitPrice`] = ['Enter a valid unit price of zero or more.'];
      }
    });

    return errors;
  }

  private hasOption(source: string, value: number | null): boolean {
    return (
      isPositiveId(value) &&
      (this.options[source] ?? []).some((option) => Number(option.value) === value)
    );
  }

  private hasCustomerSelection(value: number | null): boolean {
    return isPositiveId(value) &&
      (this.walkInCustomer?.id === value || this.customers.some((customer) => customer.id === value));
  }

  private currentSettings(): PosSettings {
    return {
      warehouseId: this.warehouseId,
      journalId: this.journalId,
      accountingPeriodId: this.accountingPeriodId,
      revenueAccountId: this.revenueAccountId,
      receivableAccountId: this.receivableAccountId,
      settlementAccountId: this.settlementAccountId,
      cardSettlementAccountId: this.cardSettlementAccountId,
      bankTransferSettlementAccountId: this.bankTransferSettlementAccountId,
      mobileWalletSettlementAccountId: this.mobileWalletSettlementAccountId,
      otherSettlementAccountId: this.otherSettlementAccountId,
      taxCodeId: this.taxCodeId,
      taxAccountId: this.taxAccountId,
      inventoryAccountId: this.inventoryAccountId,
      costOfGoodsSoldAccountId: this.costOfGoodsSoldAccountId,
      loyaltyLiabilityAccountId: this.loyaltyLiabilityAccountId,
      loyaltyExpenseAccountId: this.loyaltyExpenseAccountId,
    };
  }

  private setSetupValues(settings: PosSettings): void {
    this.warehouseId = settings.warehouseId;
    this.journalId = settings.journalId;
    this.accountingPeriodId = settings.accountingPeriodId;
    this.revenueAccountId = settings.revenueAccountId;
    this.receivableAccountId = settings.receivableAccountId;
    this.settlementAccountId = settings.settlementAccountId;
    this.cardSettlementAccountId = settings.cardSettlementAccountId;
    this.bankTransferSettlementAccountId = settings.bankTransferSettlementAccountId;
    this.mobileWalletSettlementAccountId = settings.mobileWalletSettlementAccountId;
    this.otherSettlementAccountId = settings.otherSettlementAccountId;
    this.taxCodeId = settings.taxCodeId;
    this.taxAccountId = settings.taxAccountId;
    this.inventoryAccountId = settings.inventoryAccountId;
    this.costOfGoodsSoldAccountId = settings.costOfGoodsSoldAccountId;
    this.loyaltyLiabilityAccountId = settings.loyaltyLiabilityAccountId;
    this.loyaltyExpenseAccountId = settings.loyaltyExpenseAccountId;
  }
}

function isPositiveId(value: number | null): boolean {
  return value !== null && Number.isSafeInteger(value) && value > 0;
}

function localDate(): string {
  const date = new Date();
  const offset = date.getTimezoneOffset() * 60_000;
  return new Date(date.getTime() - offset).toISOString().slice(0, 10);
}

function createReference(): string {
  return `${localDate().replace(/-/g, '')}-${Math.random().toString(36).slice(2, 8).toUpperCase()}`;
}

function serverValidationErrors(error: unknown): FormValidationErrors {
  if (
    !(error instanceof HttpErrorResponse) ||
    (error.status !== 400 && error.status !== 422) ||
    !error.error ||
    typeof error.error !== 'object' ||
    !('errors' in error.error) ||
    !error.error.errors ||
    typeof error.error.errors !== 'object'
  ) {
    return {};
  }

  return Object.fromEntries(
    Object.entries(error.error.errors).flatMap(([field, messages]) => {
      const fieldMessages = Array.isArray(messages)
        ? messages.filter(
            (message): message is string => typeof message === 'string' && !!message.trim(),
          )
        : typeof messages === 'string' && messages.trim()
          ? [messages]
          : [];
      return fieldMessages.length ? [[field, fieldMessages]] : [];
    }),
  );
}
