import { Component, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { forkJoin } from 'rxjs';
import { PosAuthService } from '../../core/pos-auth.service';
import {
  PosApiService,
  PosBalance,
  PosChoice,
  PosCustomer,
  PosData,
  PosItem,
  PosPeriod,
  PosQuote,
  PosQuoteInput,
  PosSaleInput,
  PosSaleResult,
  PosSettings,
  PosTender,
} from '../../core/pos-api.service';
import { posBranding } from '../../core/pos-branding';

interface CartLine {
  item: PosItem;
  quantity: number;
}

type SettingKey = keyof PosSettings;

interface SetupField {
  key: SettingKey;
  label: string;
  options: PosChoice[];
  optional?: boolean;
}

const EMPTY_SETTINGS: PosSettings = {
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

const PAYMENT_METHODS: PosTender['method'][] = [
  'Cash',
  'Card',
  'Bank transfer',
  'Mobile wallet',
  'Other',
];

@Component({
  selector: 'pos-counter-page',
  imports: [FormsModule],
  templateUrl: './counter.page.html',
})
export class CounterPage implements OnInit {
  private readonly api = inject(PosApiService);
  private readonly auth = inject(PosAuthService);
  private readonly router = inject(Router);

  readonly businessName = posBranding.businessName;
  readonly paymentMethods = PAYMENT_METHODS;
  loading = true;
  saving = false;
  savingSettings = false;
  error = '';
  setupError = '';
  settingsOpen = false;
  paymentOpen = false;
  receiptOpen = false;
  search = '';
  items: PosItem[] = [];
  balances: PosBalance[] = [];
  customers: PosCustomer[] = [];
  walkInCustomer: PosCustomer | null = null;
  companyName = '';
  currencyCode = '';
  warehouseOptions: PosChoice[] = [];
  journalOptions: PosChoice[] = [];
  periodOptions: PosPeriod[] = [];
  revenueAccounts: PosChoice[] = [];
  assetAccounts: PosChoice[] = [];
  liabilityAccounts: PosChoice[] = [];
  expenseAccounts: PosChoice[] = [];
  taxCodes: PosChoice[] = [];
  settings: PosSettings = { ...EMPTY_SETTINGS };
  selectedCustomerId: number | null = null;
  cart: CartLine[] = [];
  discountType: 'None' | 'Percentage' | 'Fixed' = 'None';
  discountValue = 0;
  pointsToRedeem = 0;
  quote: PosQuote | null = null;
  quoteLoading = false;
  paymentMethod: PosTender['method'] = 'Cash';
  paymentAmount = 0;
  lastSale: PosSaleResult | null = null;

  ngOnInit(): void {
    const companyId = this.auth.companyId();
    if (!companyId) {
      this.loading = false;
      this.error = 'Your register has no active company. Sign in again and select a company.';
      return;
    }

    this.api.load(companyId).subscribe({
      next: data => this.applyData(data),
      error: error => {
        this.loading = false;
        this.error = message(error, 'Could not load register data. Please try again.');
      },
    });
  }

  get filteredItems(): PosItem[] {
    const query = this.search.trim().toLocaleLowerCase();
    return this.items
      .filter(item => !query || item.sku.toLocaleLowerCase().includes(query) ||
        item.name.toLocaleLowerCase().includes(query))
      .slice(0, 60);
  }

  get selectedCustomer(): PosCustomer | null {
    return [...this.customers, ...(this.walkInCustomer ? [this.walkInCustomer] : [])]
      .find(customer => customer.id === this.selectedCustomerId) ?? null;
  }

  get subtotal(): number {
    return this.cart.reduce((sum, line) => sum + line.quantity * Number(line.item.unitSellingPrice), 0);
  }

  get setupFields(): SetupField[] {
    return [
      { key: 'warehouseId', label: 'Stock location', options: this.warehouseOptions },
      { key: 'journalId', label: 'Sales journal', options: this.journalOptions },
      { key: 'accountingPeriodId', label: 'Open accounting period', options: this.periodOptions.filter(period => period.status === 'Open') },
      { key: 'revenueAccountId', label: 'Sales revenue', options: this.revenueAccounts },
      { key: 'receivableAccountId', label: 'Receivables', options: this.assetAccounts },
      { key: 'settlementAccountId', label: 'Cash settlement', options: this.assetAccounts },
      { key: 'cardSettlementAccountId', label: 'Card settlement', options: this.assetAccounts },
      { key: 'bankTransferSettlementAccountId', label: 'Bank transfer settlement', options: this.assetAccounts },
      { key: 'mobileWalletSettlementAccountId', label: 'Mobile wallet settlement', options: this.assetAccounts },
      { key: 'otherSettlementAccountId', label: 'Other settlement', options: this.assetAccounts },
      { key: 'inventoryAccountId', label: 'Inventory asset', options: this.assetAccounts },
      { key: 'costOfGoodsSoldAccountId', label: 'Cost of goods sold', options: this.expenseAccounts },
      { key: 'loyaltyLiabilityAccountId', label: 'Loyalty points liability', options: this.liabilityAccounts },
      { key: 'loyaltyExpenseAccountId', label: 'Loyalty rewards expense', options: this.expenseAccounts },
      { key: 'taxCodeId', label: 'Sales tax code', options: this.taxCodes, optional: true },
      ...(this.settings.taxCodeId
        ? [{ key: 'taxAccountId' as const, label: 'Tax liability account', options: this.liabilityAccounts }]
        : []),
    ];
  }

  get periodError(): string {
    const period = this.periodOptions.find(option => option.value === this.settings.accountingPeriodId);
    if (!period || period.status !== 'Open') return 'Select an open period that includes today.';
    const today = localDate();
    return period.startsOn.slice(0, 10) <= today && period.endsOn.slice(0, 10) >= today
      ? ''
      : 'The selected accounting period does not include today.';
  }

  get setupComplete(): boolean {
    const required: Array<[SettingKey, PosChoice[]]> = [
      ['warehouseId', this.warehouseOptions],
      ['journalId', this.journalOptions],
      ['accountingPeriodId', this.periodOptions],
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
    const taxSelected = this.settings.taxCodeId === null ||
      this.taxCodes.some(option => option.value === this.settings.taxCodeId) &&
      this.liabilityAccounts.some(option => option.value === this.settings.taxAccountId);
    return allSelected && !this.periodError && taxSelected;
  }

  get canCheckout(): boolean {
    return this.setupComplete && this.cart.length > 0 &&
      this.selectedCustomerId !== null &&
      this.cart.every(line => line.quantity > 0 &&
        line.quantity <= this.availableQuantity(line.item.id) &&
        this.hasSellingPrice(line.item));
  }

  isPositiveAmount(value: number | string): boolean {
    return Number(value) > 0;
  }

  get isAdministrator(): boolean {
    return this.auth.isAdministrator();
  }

  get currentSettingsComplete(): boolean {
    return this.setupComplete;
  }

  availableQuantity(itemId: number): number {
    return this.balances
      .filter(balance => Number(balance.itemId) === itemId &&
        (this.settings.warehouseId === null || Number(balance.warehouseId) === this.settings.warehouseId))
      .reduce((sum, balance) => sum + Number(balance.quantity), 0);
  }

  hasSellingPrice(item: PosItem): boolean {
    return item.unitSellingPrice !== null && item.sellingPriceCurrencyCode === this.currencyCode;
  }

  addItem(item: PosItem): void {
    if (!this.hasSellingPrice(item)) {
      this.error = `Set a ${this.currencyCode} selling price for ${item.name} before adding it.`;
      return;
    }
    const available = this.availableQuantity(item.id);
    const line = this.cart.find(candidate => candidate.item.id === item.id);
    if (available < 1 || (line && line.quantity >= available)) {
      this.error = `${item.name} has no more stock available in this register's location.`;
      return;
    }
    if (line) line.quantity += 1;
    else this.cart = [...this.cart, { item, quantity: 1 }];
    this.error = '';
    this.lastSale = null;
  }

  addFirstMatch(): void {
    const item = this.filteredItems[0];
    if (!item) return;
    this.addItem(item);
    this.search = '';
  }

  changeQuantity(itemId: number, amount: number): void {
    const line = this.cart.find(candidate => candidate.item.id === itemId);
    if (!line) return;
    const next = line.quantity + amount;
    if (next <= 0) this.removeItem(itemId);
    else if (next <= this.availableQuantity(itemId)) line.quantity = next;
    else this.error = `Only ${this.availableQuantity(itemId)} units are available.`;
  }

  removeItem(itemId: number): void {
    this.cart = this.cart.filter(line => line.item.id !== itemId);
  }

  clearOrder(): void {
    this.cart = [];
    this.error = '';
    this.quote = null;
    this.discountType = 'None';
    this.discountValue = 0;
    this.pointsToRedeem = 0;
  }

  changeSetting(key: SettingKey, value: number | null): void {
    this.settings = { ...this.settings, [key]: value };
    if (key === 'taxCodeId' && value === null) this.settings.taxAccountId = null;
    this.setupError = '';
  }

  saveSettings(): void {
    const companyId = this.auth.companyId();
    if (!companyId || !this.isAdministrator || !this.setupComplete || this.savingSettings) {
      this.setupError = this.isAdministrator
        ? 'Complete the required register settings before saving.'
        : 'Only company administrators can save register settings.';
      return;
    }
    this.savingSettings = true;
    this.setupError = '';
    this.api.saveSettings(companyId, this.settings).subscribe({
      next: settings => {
        this.settings = settings;
        this.savingSettings = false;
        this.settingsOpen = false;
      },
      error: error => {
        this.savingSettings = false;
        this.setupError = message(error, 'Could not save register settings.');
      },
    });
  }

  takePayment(): void {
    if (!this.canCheckout) {
      this.error = this.setupComplete
        ? 'Choose a customer and add available, correctly priced items before checkout.'
        : 'Finish the required register setup before taking a payment.';
      if (!this.setupComplete) this.settingsOpen = true;
      return;
    }
    const companyId = this.auth.companyId();
    if (!companyId) return;
    this.quoteLoading = true;
    this.error = '';
    this.api.quote(companyId, this.quotePayload()).subscribe({
      next: quote => {
        this.quote = quote;
        this.paymentAmount = Number(quote.amountDue);
        this.paymentMethod = 'Cash';
        this.paymentOpen = true;
        this.quoteLoading = false;
      },
      error: error => {
        this.quoteLoading = false;
        this.error = message(error, 'Could not calculate the sale total.');
      },
    });
  }

  chargeCustomer(): void {
    const companyId = this.auth.companyId();
    if (!companyId || !this.quote || this.saving) return;
    const due = Number(this.quote.amountDue);
    if (!Number.isFinite(this.paymentAmount) || Math.abs(this.paymentAmount - due) >= 0.000001) {
      this.error = 'Payment must match the exact amount due.';
      return;
    }
    const reference = `${localDate().replace(/-/g, '')}-${Math.random().toString(36).slice(2, 8).toUpperCase()}`;
    const payload: PosSaleInput = {
      ...this.quotePayload(),
      invoiceNumber: `POS-${reference}`,
      paymentNumber: `POS-PAY-${reference}`,
      tenders: due > 0 ? [{
        method: this.paymentMethod,
        amount: due,
        settlementAccountId: this.accountForMethod(this.paymentMethod),
      }] : [],
      warehouseId: this.settings.warehouseId!,
      journalId: this.settings.journalId!,
      accountingPeriodId: this.settings.accountingPeriodId!,
      receivableAccountId: this.settings.receivableAccountId!,
      taxAccounts: this.settings.taxCodeId
        ? [{ taxCodeId: this.settings.taxCodeId, accountId: this.settings.taxAccountId! }]
        : [],
      settlementAccountId: this.settings.settlementAccountId!,
      inventoryAccountId: this.settings.inventoryAccountId!,
      costOfGoodsSoldAccountId: this.settings.costOfGoodsSoldAccountId!,
      loyaltyLiabilityAccountId: this.settings.loyaltyLiabilityAccountId!,
      loyaltyExpenseAccountId: this.settings.loyaltyExpenseAccountId!,
    };
    this.saving = true;
    this.error = '';
    this.api.checkout(companyId, payload).subscribe({
      next: result => {
        this.lastSale = result;
        this.cart = [];
        this.discountType = 'None';
        this.discountValue = 0;
        this.pointsToRedeem = 0;
        this.quote = null;
        this.paymentOpen = false;
        this.receiptOpen = true;
        this.saving = false;
        this.api.getBalances(companyId).subscribe({
          next: balances => this.balances = balances,
          error: error => this.error = `Sale completed, but stock could not be refreshed: ${message(error, 'refresh failed')}`,
        });
      },
      error: error => {
        this.saving = false;
        this.error = message(error, 'The sale could not be completed. No sale records were committed.');
      },
    });
  }

  closePayment(): void {
    if (this.saving) return;
    this.paymentOpen = false;
    this.quote = null;
  }

  printReceipt(): void {
    window.print();
  }

  signOut(): void {
    this.auth.logout();
    void this.router.navigate(['/login']);
  }

  formatMoney(value: number | string): string {
    const amount = Number(value);
    if (!Number.isFinite(amount) || !this.currencyCode) return String(value);
    return new Intl.NumberFormat(undefined, { style: 'currency', currency: this.currencyCode }).format(amount);
  }

  private applyData(data: PosData): void {
    this.items = data.items;
    this.balances = data.balances;
    this.walkInCustomer = data.walkInCustomer;
    this.customers = data.customers.filter(customer => customer.id !== data.walkInCustomer.id);
    this.companyName = data.company.legalName;
    this.currencyCode = data.company.functionalCurrencyCode;
    this.warehouseOptions = data.warehouses;
    this.journalOptions = data.journals;
    this.periodOptions = data.periods;
    this.revenueAccounts = data.revenueAccounts;
    this.assetAccounts = data.assetAccounts;
    this.liabilityAccounts = data.liabilityAccounts;
    this.expenseAccounts = data.expenseAccounts;
    this.taxCodes = data.taxCodes;
    this.settings = { ...data.settings };
    this.selectedCustomerId = data.walkInCustomer.id;
    this.loading = false;
    this.settingsOpen = !this.setupComplete;
  }

  private quotePayload(): PosQuoteInput {
    const customer = this.selectedCustomer;
    if (!customer) throw new Error('Select a customer before checkout.');
    return {
      partyId: customer.id,
      saleDate: localDate(),
      currencyCode: this.currencyCode,
      exchangeRate: 1,
      lines: this.cart.map(line => ({
        itemId: line.item.id,
        description: `${line.item.sku} · ${line.item.name}`,
        revenueAccountId: this.settings.revenueAccountId!,
        taxCodeId: this.settings.taxCodeId,
        quantity: line.quantity,
        unitPrice: Number(line.item.unitSellingPrice),
      })),
      discountType: this.discountType,
      discountValue: this.discountType === 'None' ? 0 : Number(this.discountValue),
      pointsToRedeem: Number(this.pointsToRedeem),
    };
  }

  private accountForMethod(method: PosTender['method']): number {
    const setting: Record<PosTender['method'], SettingKey> = {
      Cash: 'settlementAccountId',
      Card: 'cardSettlementAccountId',
      'Bank transfer': 'bankTransferSettlementAccountId',
      'Mobile wallet': 'mobileWalletSettlementAccountId',
      Other: 'otherSettlementAccountId',
    };
    return this.settings[setting[method]]!;
  }
}

function localDate(): string {
  const date = new Date();
  return new Date(date.getTime() - date.getTimezoneOffset() * 60_000).toISOString().slice(0, 10);
}

function message(error: unknown, fallback: string): string {
  if (error && typeof error === 'object' && 'error' in error) {
    const body = error.error;
    if (body && typeof body === 'object') {
      if ('detail' in body && typeof body.detail === 'string') return body.detail;
      if ('message' in body && typeof body.message === 'string') return body.message;
      if ('title' in body && typeof body.title === 'string') return body.title;
    }
  }
  if (error instanceof Error && error.message.trim()) return error.message;
  return fallback;
}
