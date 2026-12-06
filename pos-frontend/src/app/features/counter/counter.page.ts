import { ChangeDetectorRef, Component, OnDestroy, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { forkJoin, tap } from 'rxjs';
import { PosAuthService } from '../../core/pos-auth.service';
import { PosNotificationService } from '../../core/pos-notification.service';
import {
  CreatePosCustomerInput,
  PosApiService,
  PosBalance,
  PosCategory,
  PosCustomer,
  PosCompany,
  PosItem,
  PosQuote,
  PosQuoteInput,
  PosSaleInput,
  PosSaleResult,
  PosSettings,
  PosTender,
  StartSslCommerzPaymentInput,
  StartStripePaymentInput,
} from '../../core/pos-api.service';
import { PosWorkspaceHeaderComponent } from '../../shared/pos-workspace-header.component';

interface CartLine {
  item: PosItem;
  quantity: number;
  variantOptions: Record<string, string>;
}

interface PendingCartLine {
  item: PosItem;
  quantity: number;
  variantOptions?: Record<string, string>;
}

interface SplitTenderLine {
  method: RegisterTenderMethod | 'Stripe';
  amount: number | null;
  externalReference?: string;
}

type SettingKey = {
  [Key in keyof PosSettings]: PosSettings[Key] extends number | null ? Key : never
}[keyof PosSettings];

type RegisterTenderMethod = PosTender['method'];
type PaymentMethod = RegisterTenderMethod | 'SSLCOMMERZ' | 'Stripe';
type PaymentMode = 'single' | 'split';
const SSL_PENDING_ORDER_KEY = 'finora.pos.pending-sslcommerz';
const STRIPE_PENDING_ORDER_KEY = 'finora.pos.pending-stripe';
const DEFAULT_PAYMENT_METHOD: PaymentMethod = 'Cash';
const CUSTOMER_SEARCH_RESULT_LIMIT = 50;

interface PendingPaymentOrder {
  transactionId: string;
  companyId: number;
  cart: PendingCartLine[];
  discountType: 'None' | 'Percentage' | 'Fixed';
  discountValue: number;
  pointsToRedeem: number;
  selectedCustomerId: number;
  installmentPlanEnabled?: boolean;
  downPaymentAmount?: number;
  installmentCount?: number;
  installmentCadence?: 'Monthly' | 'Weekly';
}

const EMPTY_SETTINGS: PosSettings = {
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
  taxAccounts: [],
  inventoryAccountId: null,
  costOfGoodsSoldAccountId: null,
  loyaltyLiabilityAccountId: null,
  loyaltyExpenseAccountId: null,
  taxCalculationEnabled: true,
  loyaltyEnabled: true,
};

const PAYMENT_METHODS: PaymentMethod[] = [
  'Cash',
  'Card',
  'Bank transfer',
  'Mobile wallet',
  'Other',
];

const SPLIT_PAYMENT_METHODS: SplitTenderLine['method'][] = [
  'Cash',
  'Card',
  'Bank transfer',
  'Mobile wallet',
  'Other',
];

@Component({
  selector: 'pos-counter-page',
  imports: [FormsModule, PosWorkspaceHeaderComponent],
  templateUrl: './counter.page.html',
})
export class CounterPage implements OnInit, OnDestroy {
  private readonly api = inject(PosApiService);
  private readonly auth = inject(PosAuthService);
  private readonly changeDetectorRef = inject(ChangeDetectorRef);
  private readonly notifications = inject(PosNotificationService);

  readonly paymentMethods = PAYMENT_METHODS;
  readonly splitPaymentMethods = SPLIT_PAYMENT_METHODS;
  private itemsLoaded = false;
  private categoriesLoaded = false;
  private categoriesLoading = false;
  private companyLoaded = false;
  private stockLoaded = false;
  settingsLoaded = false;
  customersLoaded = false;
  loading = true;
  companyLoading = true;
  stockLoading = true;
  settingsLoading = false;
  customersLoading = false;
  saving = false;
  error = '';
  selectedItem: PosItem | null = null;
  paymentOpen = false;
  receiptOpen = false;
  search = '';
  items: PosItem[] = [];
  categories: PosCategory[] = [];
  selectedCategoryId: number | null = null;
  balances: PosBalance[] = [];
  customers: PosCustomer[] = [];
  walkInCustomer: PosCustomer | null = null;
  customerSearch = '';
  customerDropdownOpen = false;
  customerFormOpen = false;
  customerSaving = false;
  customerFormError = '';
  customerForm = { displayName: '', email: '', phone: '' };
  company: PosCompany | null = null;
  currencyCode = '';
  settings: PosSettings = { ...EMPTY_SETTINGS };
  selectedCustomerId: number | null = null;
  cart: CartLine[] = [];
  variantItem: PosItem | null = null;
  variantSelection: Record<string, string> = {};
  discountType: 'None' | 'Percentage' | 'Fixed' = 'None';
  discountValue = 0;
  pointsToRedeem = 0;
  quote: PosQuote | null = null;
  quoteLoading = false;
  installmentPlanEnabled = false;
  downPaymentAmount = 0;
  installmentCount = 3;
  installmentCadence: 'Monthly' | 'Weekly' = 'Monthly';
  paymentMode: PaymentMode = 'single';
  paymentMethod: PaymentMethod = DEFAULT_PAYMENT_METHOD;
  paymentAmount = 0;
  paymentReference = '';
  lastCashReceived = 0;
  lastCashChangeDue = 0;
  splitTenders: SplitTenderLine[] = [];
  payerEmail = '';
  payerPhone = '';
  payerAddressLine1 = '';
  payerCity = '';
  payerPostalCode = '';
  payerCountry = '';
  lastSale: PosSaleResult | null = null;
  private stripePollTimer: number | undefined;

  ngOnInit(): void {
    const companyId = this.auth.companyId();
    if (!companyId) {
      this.loading = false;
      this.companyLoading = false;
      this.stockLoading = false;
      this.error = 'Your register has no active company. Sign in again and select a company.';
      return;
    }

    this.loadItems(companyId);
    this.loadCategories();
    this.loadCompany(companyId);
    this.loadStock(companyId);
    this.loadSettings(companyId);
    this.loadCustomers();
    this.resumeSslCommerzPayment(companyId);
    this.resumeStripePayment(companyId);
  }

  ngOnDestroy(): void {
    if (this.stripePollTimer !== undefined) window.clearTimeout(this.stripePollTimer);
  }

  retryLoad(): void {
    const companyId = this.auth.companyId();
    if (!companyId) {
      this.error = 'Your register has no active company. Sign in again and select a company.';
      return;
    }

    this.error = '';
    if (!this.itemsLoaded && !this.loading) this.loadItems(companyId);
    if (!this.categoriesLoaded && !this.categoriesLoading) this.loadCategories();
    if (!this.companyLoaded && !this.companyLoading) this.loadCompany(companyId);
    if (!this.stockLoaded && !this.stockLoading) this.loadStock(companyId);
    if (!this.settingsLoaded && !this.settingsLoading) this.loadSettings(companyId);
    if (!this.customersLoaded && !this.customersLoading) this.loadCustomers();
  }

  private loadItems(companyId: number): void {
    this.loading = true;
    this.error = '';
    this.api.loadItems(companyId).subscribe({
      next: items => {
        this.items = items;
        this.itemsLoaded = true;
        this.loading = false;
        this.changeDetectorRef.markForCheck();
      },
      error: error => {
        this.loading = false;
        this.error = message(error, 'Could not load products. Please try again.');
        this.changeDetectorRef.markForCheck();
      },
      complete: () => {
        if (this.loading) {
          this.loading = false;
          this.error = 'Product loading completed without a response. Please try again.';
        }
        this.changeDetectorRef.markForCheck();
      },
    });
  }

  private loadCategories(): void {
    this.categoriesLoading = true;
    this.api.loadCategories().subscribe({
      next: categories => {
        this.categories = categories;
        this.categoriesLoaded = true;
        this.categoriesLoading = false;
        this.changeDetectorRef.markForCheck();
      },
      error: error => {
        this.categoriesLoading = false;
        this.error = message(error, 'Could not load item categories. Please try again.');
        this.changeDetectorRef.markForCheck();
      },
      complete: () => {
        if (this.categoriesLoading) {
          this.categoriesLoading = false;
          this.error = 'Item category loading completed without a response. Please try again.';
        }
        this.changeDetectorRef.markForCheck();
      },
    });
  }

  private loadCompany(companyId: number): void {
    this.companyLoading = true;
    this.api.loadCompany(companyId).subscribe({
      next: company => {
        this.company = company;
        this.currencyCode = company.functionalCurrencyCode;
        this.companyLoaded = true;
        this.companyLoading = false;
        this.changeDetectorRef.markForCheck();
      },
      error: error => {
        this.companyLoading = false;
        this.error = message(error, 'Could not load company details. Please retry.');
        this.changeDetectorRef.markForCheck();
      },
      complete: () => {
        if (this.companyLoading) {
          this.companyLoading = false;
          this.error = 'Company loading completed without a response. Please retry.';
        }
        this.changeDetectorRef.markForCheck();
      },
    });
  }

  private loadStock(companyId: number): void {
    this.stockLoading = true;
    this.api.getBalances(companyId).subscribe({
      next: balances => {
        this.balances = balances;
        this.stockLoaded = true;
        this.stockLoading = false;
        this.changeDetectorRef.markForCheck();
      },
      error: error => {
        this.stockLoading = false;
        this.error = message(error, 'Could not load stock balances. Please retry.');
        this.changeDetectorRef.markForCheck();
      },
      complete: () => {
        if (this.stockLoading) {
          this.stockLoading = false;
          this.error = 'Stock loading completed without a response. Please retry.';
        }
        this.changeDetectorRef.markForCheck();
      },
    });
  }

  private loadSettings(companyId: number): void {
    this.settingsLoading = true;
    this.error = '';
    this.api.loadSettings(companyId).subscribe({
      next: settings => {
        this.settings = settings;
        this.settingsLoading = false;
        this.settingsLoaded = true;
        this.changeDetectorRef.markForCheck();
      },
      error: error => {
        this.settingsLoading = false;
        this.error = message(error, 'Could not load POS register settings from ERP.');
        this.changeDetectorRef.markForCheck();
      },
      complete: () => {
        if (this.settingsLoading) {
          this.settingsLoading = false;
          this.error = 'POS register settings completed without a response. Please retry.';
        }
        this.changeDetectorRef.markForCheck();
      },
    });
  }

  private loadCustomers(): void {
    this.customersLoading = true;
    this.api.loadCustomers().pipe(
      tap(data => this.applyCustomers(data.customers, data.walkInCustomer)),
    ).subscribe({
      next: () => {
        this.customersLoading = false;
        this.customersLoaded = true;
        this.changeDetectorRef.markForCheck();
      },
      error: error => {
        this.customersLoading = false;
        this.error = message(error, 'Could not load customers. Please retry.');
        this.changeDetectorRef.markForCheck();
      },
      complete: () => {
        if (this.customersLoading) {
          this.customersLoading = false;
          this.error = 'Customer loading completed without a response. Please retry.';
        }
        this.changeDetectorRef.markForCheck();
      },
    });
  }

  get filteredItems(): PosItem[] {
    const query = this.search.trim().toLocaleLowerCase();
    return this.items
      .filter(item => (this.selectedCategoryId === null || item.categoryId === this.selectedCategoryId) &&
        (!query || item.sku.toLocaleLowerCase().includes(query) ||
          item.name.toLocaleLowerCase().includes(query) ||
          (item.description ?? '').toLocaleLowerCase().includes(query)))
      .slice(0, 60);
  }

  categoryName(categoryId: number): string {
    return this.categories.find(category => category.id === categoryId)?.name ?? 'Uncategorized';
  }

  canAddItem(item: PosItem): boolean {
    return !this.companyLoading && !this.stockLoading &&
      this.cartQuantityForItem(item.id) < this.availableQuantity(item.id) &&
      this.hasSellingPrice(item);
  }

  showItemDetails(item: PosItem): void {
    this.selectedItem = item;
  }

  closeItemDetails(): void {
    this.selectedItem = null;
  }

  get selectedCustomer(): PosCustomer | null {
    return [...this.customers, ...(this.walkInCustomer ? [this.walkInCustomer] : [])]
      .find(customer => customer.id === this.selectedCustomerId) ?? null;
  }

  get matchingCustomers(): PosCustomer[] {
    const query = this.customerSearch.trim().toLowerCase();
    const customers = [...(this.walkInCustomer ? [this.walkInCustomer] : []), ...this.customers];
    if (!query) return customers;
    return customers.filter(customer =>
      [customer.displayName, customer.partyNo, customer.email ?? '', customer.phone ?? '']
        .some(value => value.toLowerCase().includes(query)),
    );
  }

  get filteredCustomers(): PosCustomer[] {
    return this.matchingCustomers.slice(0, CUSTOMER_SEARCH_RESULT_LIMIT);
  }

  get hasMoreCustomerResults(): boolean {
    return this.matchingCustomers.length > CUSTOMER_SEARCH_RESULT_LIMIT;
  }

  selectCustomer(customer: PosCustomer): void {
    if (this.selectedCustomerId !== customer.id) {
      this.pointsToRedeem = 0;
      this.quote = null;
    }
    this.selectedCustomerId = customer.id;
    this.customerSearch = '';
    this.customerDropdownOpen = false;
  }

  redeemMaximumPoints(): void {
    const companyId = this.auth.companyId();
    if (!companyId || !this.selectedCustomer || this.selectedCustomer.partyNo === 'WALK-IN') return;

    this.quoteLoading = true;
    this.error = '';
    this.api.quote(companyId, { ...this.quotePayload(), pointsToRedeem: 0 }).subscribe({
      next: quote => {
        this.pointsToRedeem = Math.min(
          quote.availablePoints,
          Math.floor(Number(quote.grandTotal) * 100),
        );
        this.customers = this.customers.map(customer => customer.id === this.selectedCustomerId
          ? { ...customer, loyaltyPoints: quote.availablePoints }
          : customer);
        this.quoteLoading = false;
        this.changeDetectorRef.markForCheck();
      },
      error: error => {
        this.quoteLoading = false;
        this.error = message(error, "Could not load the customer's loyalty balance.");
        this.changeDetectorRef.markForCheck();
      },
    });
  }

  openNewCustomerForm(): void {
    this.customerFormError = '';
    this.customerForm = { displayName: '', email: '', phone: '' };
    this.customerFormOpen = true;
    this.customerDropdownOpen = false;
  }

  closeNewCustomerForm(): void {
    if (this.customerSaving) return;
    this.customerFormOpen = false;
    this.customerFormError = '';
  }

  saveNewCustomer(): void {
    if (this.customerSaving) return;
    const customer: CreatePosCustomerInput = {
      partyNo: null,
      displayName: this.customerForm.displayName.trim(),
      email: this.customerForm.email.trim() || null,
      phone: this.customerForm.phone.trim() || null,
    };
    if (!customer.displayName || customer.displayName.length > 200) {
      this.customerFormError = 'Enter a customer name (up to 200 characters).';
      return;
    }

    this.customerSaving = true;
    this.customerFormError = '';
    this.api.createCustomer(customer).subscribe({
      next: createdCustomer => {
        this.customers = [...this.customers, createdCustomer]
          .sort((left, right) => left.displayName.localeCompare(right.displayName));
        this.selectedCustomerId = createdCustomer.id;
        this.customerSearch = '';
        this.customerDropdownOpen = false;
        this.customerFormOpen = false;
        this.customerForm = { displayName: '', email: '', phone: '' };
        this.customerSaving = false;
        this.changeDetectorRef.markForCheck();
      },
      error: error => {
        this.customerSaving = false;
        this.customerFormError = message(error, 'Could not add the customer.');
        this.changeDetectorRef.markForCheck();
      },
    });
  }

  get subtotal(): number {
    return this.cart.reduce((sum, line) => sum + line.quantity * Number(line.item.unitSellingPrice), 0);
  }

  get amountToCollect(): number {
    if (!this.quote) return 0;
    return this.installmentPlanEnabled
      ? Math.max(0, Number(this.downPaymentAmount) - Number(this.quote.pointsRedemptionAmount))
      : Number(this.quote.amountDue);
  }

  get installmentPlanValid(): boolean {
    if (!this.installmentPlanEnabled) return true;
    return this.selectedCustomer !== null &&
      this.selectedCustomer.partyNo !== 'WALK-IN' &&
      Number.isFinite(this.downPaymentAmount) &&
      this.downPaymentAmount >= Number(this.quote?.pointsRedemptionAmount ?? 0) &&
    this.downPaymentAmount < Number(this.quote?.grandTotal ?? 0) &&
      Number.isInteger(this.installmentCount) &&
    this.installmentCount >= 2 &&
      this.installmentCount <= 120;
  }

  get registerSetupComplete(): boolean {
    const requiredSettings = [
      this.settings.warehouseId,
      this.settings.journalId,
      this.settings.accountingPeriodId,
      this.settings.revenueAccountId,
      this.settings.receivableAccountId,
      this.settings.settlementAccountId,
      this.settings.cardSettlementAccountId,
      this.settings.bankTransferSettlementAccountId,
      this.settings.mobileWalletSettlementAccountId,
      this.settings.otherSettlementAccountId,
      this.settings.inventoryAccountId,
      this.settings.costOfGoodsSoldAccountId,
      this.settings.loyaltyLiabilityAccountId,
      this.settings.loyaltyExpenseAccountId,
    ];
    const requiredSettingsPresent = requiredSettings.every(value =>
      typeof value === 'number' && Number.isSafeInteger(value) && value > 0,
    );
    const taxSettingsPresent = (this.settings.taxAccounts ?? []).every(mapping =>
      Number.isSafeInteger(mapping.taxCodeId) && mapping.taxCodeId > 0 &&
      Number.isSafeInteger(mapping.accountId) && mapping.accountId > 0,
    ) && (this.settings.taxCodeId === null
      ? this.settings.taxAccountId === null
      : Number.isSafeInteger(this.settings.taxCodeId) &&
        this.settings.taxCodeId > 0 &&
        typeof this.settings.taxAccountId === 'number' &&
        Number.isSafeInteger(this.settings.taxAccountId) &&
        this.settings.taxAccountId > 0);
    return requiredSettingsPresent && taxSettingsPresent;
  }

  get canCheckout(): boolean {
    return this.settingsLoaded && this.registerSetupComplete && this.cart.length > 0 &&
      this.selectedCustomerId !== null &&
      this.cart.every(line => line.quantity > 0 &&
        this.cartQuantityForItem(line.item.id) <= this.availableQuantity(line.item.id) &&
        this.hasSellingPrice(line.item));
  }

  get splitTenderTotal(): number {
    return this.splitTenders.reduce((sum, tender) => sum + Number(tender.amount ?? 0), 0);
  }

  get cashChangeDue(): number {
    if (this.paymentMode !== 'single' || this.paymentMethod !== 'Cash') return 0;
    const received = Number(this.paymentAmount);
    return Number.isFinite(received) ? Math.max(0, received - this.amountToCollect) : 0;
  }

  get splitPaymentBalanced(): boolean {
    const due = this.amountToCollect;
    const methods = this.splitTenders.map(tender => tender.method);
    return this.splitTenders.length >= 2 &&
      this.splitTenders.length <= 5 &&
      new Set(methods).size === methods.length &&
      this.splitTenders.every(tender => Number.isFinite(tender.amount) && Number(tender.amount) > 0) &&
      Number.isFinite(due) &&
      Math.abs(this.splitTenderTotal - due) < 0.000001;
  }

  get splitBalanceMessage(): string {
    const difference = this.amountToCollect - this.splitTenderTotal;
    if (this.splitTenders.some(tender => !Number.isFinite(tender.amount) || Number(tender.amount) <= 0))
      return 'Enter a positive amount for each method.';
    const methods = this.splitTenders.map(tender => tender.method);
    if (new Set(methods).size !== this.splitTenders.length)
      return 'Use each payment method once.';
    if (Math.abs(difference) < 0.000001) return 'Fully allocated';
    return difference > 0
      ? `Remaining ${this.formatMoney(difference)}`
      : `Over by ${this.formatMoney(Math.abs(difference))}`;
  }

  get usesStripePayment(): boolean {
    return this.paymentMode === 'single'
      ? this.paymentMethod === 'Stripe'
      : this.splitTenders.some(tender => tender.method === 'Stripe');
  }

  get stripeAmountToCollect(): number {
    if (this.paymentMode === 'single') return this.amountToCollect;
    return Number(this.splitTenders.find(tender => tender.method === 'Stripe')?.amount ?? 0);
  }

  isPositiveAmount(value: number | string): boolean {
    return Number(value) > 0;
  }

  startSplitPayment(): void {
    if (this.paymentMode === 'split') return;
    const firstMethod = this.paymentMethod === 'SSLCOMMERZ' || this.paymentMethod === 'Stripe'
      ? SPLIT_PAYMENT_METHODS[0]
      : this.paymentMethod;
    const secondMethod = SPLIT_PAYMENT_METHODS.find(method => method !== firstMethod);
    if (!secondMethod) return;
    this.paymentMode = 'split';
    this.splitTenders = [
      { method: firstMethod, amount: this.amountToCollect },
      { method: secondMethod, amount: 0 },
    ];
    this.error = '';
  }

  useSinglePayment(): void {
    const firstTender = this.splitTenders[0];
    this.paymentMethod = firstTender?.method ?? DEFAULT_PAYMENT_METHOD;
    this.paymentReference = firstTender?.externalReference ?? '';
    this.paymentAmount = this.amountToCollect;
    this.splitTenders = [];
    this.paymentMode = 'single';
    this.error = '';
  }

  setPaymentMethod(method: PaymentMethod): void {
    if (method !== this.paymentMethod) this.paymentReference = '';
    this.paymentMethod = method;
  }

  setSplitTenderMethod(tender: SplitTenderLine, method: SplitTenderLine['method']): void {
    if (method !== tender.method) delete tender.externalReference;
    tender.method = method;
  }

  addSplitTender(): void {
    if (this.splitTenders.length >= 5) return;
    const method = SPLIT_PAYMENT_METHODS.find(candidate =>
      !this.splitTenders.some(tender => tender.method === candidate),
    );
    if (!method) return;
    this.splitTenders = [...this.splitTenders, { method, amount: 0 }];
    this.error = '';
  }

  removeSplitTender(index: number): void {
    if (this.splitTenders.length <= 2) return;
    this.splitTenders = this.splitTenders.filter((_, tenderIndex) => tenderIndex !== index);
    this.error = '';
  }

  isSplitMethodInUse(method: SplitTenderLine['method'], currentIndex: number): boolean {
    const otherMethods = this.splitTenders
      .filter((_, index) => index !== currentIndex)
      .map(tender => tender.method);
    return otherMethods.includes(method);
  }

  setInstallmentPlanEnabled(enabled: boolean): void {
    this.installmentPlanEnabled = enabled;
    if (enabled && this.paymentMode === 'split') {
      this.paymentMode = 'single';
      this.splitTenders = [];
    }
    this.syncPaymentAmount();
  }

  syncPaymentAmount(): void {
    this.paymentAmount = this.amountToCollect;
    if (this.paymentMode === 'split' && this.splitTenders.length)
      this.splitTenders[0].amount = this.amountToCollect;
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
    if (item.variantOptions?.length) {
      this.variantItem = item;
      this.variantSelection = Object.fromEntries(
        item.variantOptions.map(option => [option.name, option.values[0] ?? '']),
      );
      this.error = '';
      return;
    }
    this.addVariantToCart(item, {});
  }

  confirmVariantSelection(): void {
    const item = this.variantItem;
    if (!item) return;
    const options = item.variantOptions ?? [];
    if (Object.keys(this.variantSelection).length !== options.length ||
        options.some(option => !option.values.includes(this.variantSelection[option.name] ?? ''))) {
      this.error = 'Choose a valid value for every product option.';
      return;
    }
    const added = this.addVariantToCart(item, Object.fromEntries(
      options.map(option => [option.name, this.variantSelection[option.name]]),
    ));
    if (added) this.cancelVariantSelection();
  }

  cancelVariantSelection(): void {
    this.variantItem = null;
    this.variantSelection = {};
    this.error = '';
  }

  private addVariantToCart(item: PosItem, variantOptions: Record<string, string>): boolean {
    const available = this.availableQuantity(item.id);
    const itemQuantity = this.cartQuantityForItem(item.id);
    if (available < 1 || itemQuantity >= available) {
      this.error = `${item.name} has no more stock available in this register's location.`;
      return false;
    }
    const key = cartLineKey(item.id, variantOptions);
    const line = this.cart.find(candidate => cartLineKey(candidate.item.id, candidate.variantOptions) === key);
    if (line) line.quantity += 1;
    else this.cart = [...this.cart, { item, quantity: 1, variantOptions: { ...variantOptions } }];
    this.error = '';
    this.lastSale = null;
    return true;
  }

  cartLineKey(line: CartLine): string {
    return cartLineKey(line.item.id, line.variantOptions);
  }

  variantDescription(variantOptions: Record<string, string>): string {
    return Object.entries(variantOptions).map(([name, value]) => `${name}: ${value}`).join(', ');
  }

  cartQuantityForItem(itemId: number): number {
    return this.cart
      .filter(line => line.item.id === itemId)
      .reduce((total, line) => total + line.quantity, 0);
  }

  addFirstMatch(): void {
    const item = this.filteredItems[0];
    if (!item) return;
    this.addItem(item);
    this.search = '';
  }

  changeQuantity(line: CartLine, amount: number): void {
    const currentLine = this.cart.find(candidate => this.cartLineKey(candidate) === this.cartLineKey(line));
    if (!currentLine) return;
    const next = currentLine.quantity + amount;
    const itemQuantity = this.cartQuantityForItem(currentLine.item.id);
    if (next <= 0) this.removeItem(currentLine);
    else if (itemQuantity - currentLine.quantity + next <= this.availableQuantity(currentLine.item.id)) {
      currentLine.quantity = next;
      this.error = '';
    } else {
      this.error = `Only ${this.availableQuantity(currentLine.item.id)} units are available.`;
    }
  }

  removeItem(line: CartLine): void {
    const key = this.cartLineKey(line);
    this.cart = this.cart.filter(candidate => this.cartLineKey(candidate) !== key);
  }

  async clearOrder(): Promise<void> {
    if (!this.cart.length) return;
    const confirmed = await this.notifications.confirm({
      title: 'Clear current order?',
      text: 'This will remove all items and reset the order adjustments.',
      confirmButtonText: 'Clear order',
      cancelButtonText: 'Keep order',
      confirmButtonVariant: 'danger',
    });
    if (!confirmed) return;

    this.cart = [];
    this.error = '';
    this.quote = null;
    this.discountType = 'None';
    this.discountValue = 0;
    this.pointsToRedeem = 0;
    this.changeDetectorRef.markForCheck();
    this.notifications.info('Current order cleared.');
  }

  takePayment(): void {
    if (this.settingsLoaded && !this.registerSetupComplete) {
      this.error = 'Register setup is incomplete. Ask a company administrator to finish it in ERP Settings > POS Register.';
      return;
    }
    if (!this.canCheckout) {
      this.error = 'Choose a customer and add available, correctly priced items before checkout.';
      return;
    }
    const companyId = this.auth.companyId();
    if (!companyId) return;
    this.quoteLoading = true;
    this.error = '';
    this.api.quote(companyId, this.quotePayload()).subscribe({
      next: quote => {
        this.quote = quote;
        this.installmentPlanEnabled = false;
        this.downPaymentAmount = 0;
        this.installmentCount = 3;
        this.installmentCadence = 'Monthly';
        this.paymentAmount = Number(quote.amountDue);
        this.paymentReference = '';
        this.lastCashReceived = 0;
        this.lastCashChangeDue = 0;
        this.paymentMethod = DEFAULT_PAYMENT_METHOD;
        this.paymentMode = 'single';
        this.splitTenders = [];
        this.payerEmail = this.selectedCustomer?.email ?? '';
        this.payerPhone = this.selectedCustomer?.phone ?? '';
        this.payerAddressLine1 = '';
        this.payerCity = '';
        this.payerPostalCode = '';
        this.payerCountry = '';
        this.paymentOpen = true;
        this.quoteLoading = false;
        this.changeDetectorRef.markForCheck();
      },
      error: error => {
        this.quoteLoading = false;
        this.error = message(error, 'Could not calculate the sale total.');
        this.changeDetectorRef.markForCheck();
      },
    });
  }

  chargeCustomer(): void {
    const companyId = this.auth.companyId();
    if (!companyId || !this.quote || this.saving) return;
    const due = this.amountToCollect;
    if (!this.installmentPlanValid) {
      this.error = this.selectedCustomer?.partyNo === 'WALK-IN'
        ? 'Installment sales require a named customer.'
        : 'Enter a down payment below the invoice total that covers points redeemed, and choose 2–120 payments.';
      return;
    }
    if (due > 0 && this.paymentMode === 'single') {
      const received = Number(this.paymentAmount);
      if (!Number.isFinite(received) ||
          (this.paymentMethod === 'Cash'
            ? received + 0.000001 < due
            : Math.abs(received - due) >= 0.000001)) {
        this.error = this.paymentMethod === 'Cash'
          ? 'Cash received must cover the amount due.'
          : 'Payment must match the exact amount due.';
        return;
      }
    }
    if (due > 0 && this.paymentMode === 'split' && !this.splitPaymentBalanced) {
      this.error = 'Split payment amounts must be positive and add up to the exact amount due.';
      return;
    }
    const reference = `${localDate().replace(/-/g, '')}-${Math.random().toString(36).slice(2, 8).toUpperCase()}`;
    const method: PosTender['method'] =
      this.paymentMethod === 'SSLCOMMERZ' || this.paymentMethod === 'Stripe'
        ? 'Card'
        : this.paymentMethod;
    const tenders: PosTender[] = due <= 0
      ? []
      : this.paymentMode === 'split'
        ? this.splitTenders.flatMap(tender => {
            if (tender.method === 'Stripe') return [];
            return [{
              method: tender.method,
              amount: Number(tender.amount),
              settlementAccountId: this.accountForMethod(tender.method),
              ...(tender.method !== 'Cash' && tender.externalReference?.trim()
                ? { externalReference: tender.externalReference.trim() }
                : {}),
            }];
          })
        : this.paymentMethod === 'Stripe'
          ? []
        : [{
            method,
            amount: due,
            settlementAccountId: this.accountForMethod(method),
            ...(method !== 'Cash' && this.paymentReference.trim()
              ? { externalReference: this.paymentReference.trim() }
              : {}),
          }];
    const payload: PosSaleInput = {
      ...this.quotePayload(),
      invoiceNumber: `POS-${reference}`,
      paymentNumber: `POS-PAY-${reference}`,
      tenders,
      warehouseId: this.settings.warehouseId!,
      journalId: this.settings.journalId!,
      accountingPeriodId: this.settings.accountingPeriodId!,
      receivableAccountId: this.settings.receivableAccountId!,
      taxAccounts: isCanadianCompany(this.company)
        ? this.settings.taxAccounts
        : this.settings.taxCodeId
          ? [{ taxCodeId: this.settings.taxCodeId, accountId: this.settings.taxAccountId! }]
          : [],
      settlementAccountId: this.settings.settlementAccountId!,
      inventoryAccountId: this.settings.inventoryAccountId!,
      costOfGoodsSoldAccountId: this.settings.costOfGoodsSoldAccountId!,
      loyaltyLiabilityAccountId: this.settings.loyaltyLiabilityAccountId!,
      loyaltyExpenseAccountId: this.settings.loyaltyExpenseAccountId!,
      ...(this.installmentPlanEnabled ? {
        installmentSale: {
          downPaymentAmount: Number(this.downPaymentAmount),
          installmentCount: Number(this.installmentCount),
          cadence: this.installmentCadence,
        },
      } : {}),
    };
    if (due > 0 && this.usesStripePayment) {
      const request: StartStripePaymentInput = {
        sale: payload,
        stripeAmount: this.stripeAmountToCollect,
        customerEmail: this.selectedCustomer?.email ?? null,
      };
      this.saving = true;
      this.error = '';
      this.api.startStripePayment(companyId, request).subscribe({
        next: result => {
          try {
            this.savePendingOrder(result.transactionId, companyId, STRIPE_PENDING_ORDER_KEY);
          } catch (error) {
            if (!(error instanceof DOMException)) throw error;
            this.saving = false;
            this.error = 'Could not preserve the basket before opening the secure payment page. Please retry.';
            this.changeDetectorRef.markForCheck();
            return;
          }
          window.location.assign(result.gatewayUrl);
        },
        error: error => {
          this.saving = false;
          this.error = message(error, 'Could not start the Stripe payment.');
          this.changeDetectorRef.markForCheck();
        },
      });
      return;
    }

    if (due > 0 && this.paymentMode === 'single' && this.paymentMethod === 'SSLCOMMERZ') {
      if (due < 10 || due > 500000) {
        this.error = 'SSLCOMMERZ supports payment amounts from BDT 10.00 to BDT 500,000.00.';
        return;
      }
      const request: StartSslCommerzPaymentInput = {
        sale: payload,
        customer: {
          email: this.payerEmail.trim(),
          phone: this.payerPhone.trim(),
          addressLine1: this.payerAddressLine1.trim(),
          city: this.payerCity.trim(),
          postalCode: this.payerPostalCode.trim(),
          country: this.payerCountry.trim(),
        },
      };
      this.saving = true;
      this.error = '';
      this.api.startSslCommerzPayment(companyId, request).subscribe({
        next: result => {
          try {
            this.savePendingOrder(result.transactionId, companyId);
          } catch (error) {
            if (!(error instanceof DOMException)) throw error;
            this.saving = false;
            this.error = 'Could not preserve the basket before opening the secure payment page. Please retry.';
            this.changeDetectorRef.markForCheck();
            return;
          }
          window.location.assign(result.gatewayUrl);
        },
        error: error => {
          this.saving = false;
          this.error = message(error, 'Could not start the SSLCOMMERZ payment.');
          this.changeDetectorRef.markForCheck();
        },
      });
      return;
    }

    this.saving = true;
    this.error = '';
    const cashReceived = this.paymentMode === 'single' && this.paymentMethod === 'Cash'
      ? Number(this.paymentAmount)
      : 0;
    const cashChange = this.cashChangeDue;
    this.api.checkout(companyId, payload).subscribe({
      next: result => {
        this.lastCashReceived = cashReceived;
        this.lastCashChangeDue = cashChange;
        this.finishSale(result, companyId);
      },
      error: error => {
        this.saving = false;
        this.error = message(error, 'The sale could not be completed. No sale records were committed.');
        this.changeDetectorRef.markForCheck();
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

  formatMoney(value: number | string): string {
    const amount = Number(value);
    if (!Number.isFinite(amount) || !this.currencyCode) return String(value);
    return new Intl.NumberFormat(undefined, { style: 'currency', currency: this.currencyCode }).format(amount);
  }

  installmentBalance(sale: PosSaleResult): number {
    const paid = sale.payments.reduce((total, payment) => total + Number(payment.amount), 0);
    return Math.max(0, Number(sale.invoice.grandTotal) - paid);
  }

  private applyCustomers(customers: PosCustomer[], walkInCustomer: PosCustomer): void {
    this.walkInCustomer = walkInCustomer;
    this.customers = customers.filter(customer => customer.id !== walkInCustomer.id);
    const validCustomerIds = new Set([walkInCustomer.id, ...this.customers.map(customer => customer.id)]);
    if (this.selectedCustomerId === null || !validCustomerIds.has(this.selectedCustomerId))
      this.selectedCustomerId = walkInCustomer.id;
  }

  private savePendingOrder(
    transactionId: string,
    companyId: number,
    storageKey = SSL_PENDING_ORDER_KEY,
  ): void {
    const pending: PendingPaymentOrder = {
      transactionId,
      companyId,
      cart: this.cart,
      discountType: this.discountType,
      discountValue: this.discountValue,
      pointsToRedeem: this.pointsToRedeem,
      selectedCustomerId: this.selectedCustomerId!,
      installmentPlanEnabled: this.installmentPlanEnabled,
      downPaymentAmount: this.downPaymentAmount,
      installmentCount: this.installmentCount,
      installmentCadence: this.installmentCadence,
    };
    sessionStorage.setItem(storageKey, JSON.stringify(pending));
  }

  private resumeSslCommerzPayment(companyId: number): void {
    const params = new URLSearchParams(window.location.search);
    const transactionId = params.get('sslcommerz_transaction');
    if (!transactionId) return;

    this.saving = true;
    this.api.getSslCommerzPaymentStatus(companyId, transactionId).subscribe({
      next: result => {
        if (result.status === 'Completed' && result.sale) {
          this.removePaymentReturnQuery();
          sessionStorage.removeItem(SSL_PENDING_ORDER_KEY);
          this.finishSale(result.sale, companyId);
        } else if (result.status === 'Failed' || result.status === 'Cancelled') {
          this.removePaymentReturnQuery();
          this.restorePendingOrder(transactionId, companyId);
          sessionStorage.removeItem(SSL_PENDING_ORDER_KEY);
          this.saving = false;
          this.error = result.status === 'Cancelled'
            ? 'The online payment was cancelled. Your order is back in the basket.'
            : 'The online payment was not completed. Your order is back in the basket.';
          this.changeDetectorRef.markForCheck();
        } else if (result.status === 'RequiresReview') {
          this.removePaymentReturnQuery();
          sessionStorage.removeItem(SSL_PENDING_ORDER_KEY);
          this.saving = false;
          this.error = 'Payment was confirmed, but the sale needs administrator review. Do not retry the payment.';
          this.changeDetectorRef.markForCheck();
        } else {
          this.saving = false;
          this.error = 'The online payment is still unconfirmed. Do not retry it yet; check the transaction with an administrator.';
          this.changeDetectorRef.markForCheck();
        }
      },
      error: error => {
        this.saving = false;
        this.error = message(error, 'Could not confirm the SSLCOMMERZ payment status.');
        this.changeDetectorRef.markForCheck();
      },
    });
  }

  private restorePendingOrder(transactionId: string, companyId: number): void {
    this.restorePendingOrderFromStorage(transactionId, companyId, SSL_PENDING_ORDER_KEY);
  }

  private restorePendingOrderFromStorage(
    transactionId: string,
    companyId: number,
    storageKey: string,
  ): void {
    const stored = sessionStorage.getItem(storageKey);
    if (!stored) return;
    try {
      const value: unknown = JSON.parse(stored);
      if (!isPendingPaymentOrder(value) ||
          value.transactionId !== transactionId ||
          value.companyId !== companyId)
        return;
      this.cart = value.cart.map(line => ({
        ...line,
        variantOptions: line.variantOptions ?? {},
      }));
      this.discountType = value.discountType;
      this.discountValue = value.discountValue;
      this.pointsToRedeem = value.pointsToRedeem;
      this.selectedCustomerId = value.selectedCustomerId;
      this.installmentPlanEnabled = value.installmentPlanEnabled ?? false;
      this.downPaymentAmount = value.downPaymentAmount ?? 0;
      this.installmentCount = value.installmentCount ?? 3;
      this.installmentCadence = value.installmentCadence ?? 'Monthly';
    } catch (error) {
      if (error instanceof SyntaxError)
        this.error = 'The saved order could not be restored after the online payment.';
      else
        throw error;
    }
  }

  private resumeStripePayment(companyId: number): void {
    const params = new URLSearchParams(window.location.search);
    const transactionId = params.get('stripe_transaction');
    if (!transactionId) return;
    this.saving = true;
    this.checkStripePaymentStatus(companyId, transactionId, 0);
  }

  private checkStripePaymentStatus(
    companyId: number,
    transactionId: string,
    attempt: number,
  ): void {
    this.api.getStripePaymentStatus(companyId, transactionId).subscribe({
      next: result => {
        if (result.status === 'Completed' && result.sale) {
          this.removePaymentReturnQuery();
          sessionStorage.removeItem(STRIPE_PENDING_ORDER_KEY);
          this.finishSale(result.sale, companyId);
        } else if (result.status === 'Failed' || result.status === 'Cancelled') {
          this.removePaymentReturnQuery();
          this.restorePendingOrderFromStorage(transactionId, companyId, STRIPE_PENDING_ORDER_KEY);
          sessionStorage.removeItem(STRIPE_PENDING_ORDER_KEY);
          this.saving = false;
          this.error = result.status === 'Cancelled'
            ? 'The Stripe payment was cancelled. Your order is back in the basket.'
            : 'The Stripe payment was not completed. Your order is back in the basket.';
          this.changeDetectorRef.markForCheck();
        } else if (result.status === 'RequiresReview') {
          this.removePaymentReturnQuery();
          sessionStorage.removeItem(STRIPE_PENDING_ORDER_KEY);
          this.saving = false;
          this.error = 'Payment was confirmed, but the sale needs administrator review. Do not retry the payment.';
          this.changeDetectorRef.markForCheck();
        } else if (attempt < 10) {
          this.stripePollTimer = window.setTimeout(
            () => this.checkStripePaymentStatus(companyId, transactionId, attempt + 1),
            1000,
          );
        } else {
          this.saving = false;
          this.error = 'Stripe is still confirming this payment. Do not retry it; refresh this page or check with an administrator.';
          this.changeDetectorRef.markForCheck();
        }
      },
      error: error => {
        this.saving = false;
        this.error = message(error, 'Could not confirm the Stripe payment status.');
        this.changeDetectorRef.markForCheck();
      },
    });
  }

  private removePaymentReturnQuery(): void {
    window.history.replaceState({}, '', window.location.pathname);
  }

  private finishSale(result: PosSaleResult, companyId: number): void {
    this.lastSale = result;
    this.customers = this.customers.map(customer => customer.id === this.selectedCustomerId
      ? { ...customer, loyaltyPoints: result.pointsBalance }
      : customer);
    this.cart = [];
    this.discountType = 'None';
    this.discountValue = 0;
    this.pointsToRedeem = 0;
    this.installmentPlanEnabled = false;
    this.downPaymentAmount = 0;
    this.quote = null;
    this.paymentOpen = false;
    this.receiptOpen = true;
    this.saving = false;
    this.changeDetectorRef.markForCheck();
    this.api.getBalances(companyId).subscribe({
      next: balances => {
        this.balances = balances;
        this.changeDetectorRef.markForCheck();
      },
      error: error => {
        this.error = `Sale completed, but stock could not be refreshed: ${message(error, 'refresh failed')}`;
        this.changeDetectorRef.markForCheck();
      },
    });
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
        description: `${line.item.sku} · ${line.item.name}${line.variantOptions && Object.keys(line.variantOptions).length
          ? ` (${this.variantDescription(line.variantOptions)})`
          : ''}`,
        revenueAccountId: this.settings.revenueAccountId!,
        taxCodeId: isCanadianCompany(this.company) ? null : this.settings.taxCodeId,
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

function isCanadianCompany(company: PosCompany | null): boolean {
  const country = company?.country?.trim().toLowerCase();
  return country === 'ca' || country === 'can' || country === 'canada';
}

function localDate(): string {
  const date = new Date();
  return new Date(date.getTime() - date.getTimezoneOffset() * 60_000).toISOString().slice(0, 10);
}

function message(error: unknown, fallback: string): string {
  if (error && typeof error === 'object' && 'error' in error) {
    const body = error.error;
    if (body && typeof body === 'object') {
      if ('error' in body && typeof body.error === 'string') return body.error;
      if ('detail' in body && typeof body.detail === 'string') return body.detail;
      if ('message' in body && typeof body.message === 'string') return body.message;
      if ('errors' in body && body.errors && typeof body.errors === 'object') {
        const validationMessages = Object.values(body.errors).flatMap(value =>
          Array.isArray(value)
            ? value.filter((entry): entry is string => typeof entry === 'string')
            : typeof value === 'string' ? [value] : [],
        );
        if (validationMessages.length) return validationMessages.join(' ');
      }
      if ('title' in body && typeof body.title === 'string') return body.title;
    }
  }
  if (error instanceof Error && error.message.trim()) return error.message;
  return fallback;
}

function isPendingPaymentOrder(value: unknown): value is PendingPaymentOrder {
  if (!isRecord(value) || !Array.isArray(value['cart'])) return false;
  return typeof value['transactionId'] === 'string' &&
    typeof value['companyId'] === 'number' && Number.isSafeInteger(value['companyId']) &&
    value['companyId'] > 0 &&
    value['cart'].every(isStoredCartLine) &&
    (value['discountType'] === 'None' || value['discountType'] === 'Percentage' || value['discountType'] === 'Fixed') &&
    typeof value['discountValue'] === 'number' && Number.isFinite(value['discountValue']) &&
    typeof value['pointsToRedeem'] === 'number' && Number.isSafeInteger(value['pointsToRedeem']) &&
    typeof value['selectedCustomerId'] === 'number' && Number.isSafeInteger(value['selectedCustomerId']) &&
    value['selectedCustomerId'] > 0 &&
    (value['installmentPlanEnabled'] === undefined || typeof value['installmentPlanEnabled'] === 'boolean') &&
    (value['downPaymentAmount'] === undefined ||
      typeof value['downPaymentAmount'] === 'number' && Number.isFinite(value['downPaymentAmount'])) &&
    (value['installmentCount'] === undefined ||
      typeof value['installmentCount'] === 'number' && Number.isInteger(value['installmentCount'])) &&
    (value['installmentCadence'] === undefined ||
      value['installmentCadence'] === 'Monthly' || value['installmentCadence'] === 'Weekly');
}

function isStoredCartLine(value: unknown): value is PendingCartLine {
  if (!isRecord(value) || !isRecord(value['item'])) return false;
  const item = value['item'];
  return typeof value['quantity'] === 'number' && Number.isSafeInteger(value['quantity']) &&
    value['quantity'] > 0 &&
    (value['variantOptions'] === undefined || isStringRecord(value['variantOptions'])) &&
    Number.isSafeInteger(item['id']) &&
    typeof item['sku'] === 'string' &&
    typeof item['name'] === 'string' &&
    typeof item['baseUnitCode'] === 'string' &&
    (item['unitSellingPrice'] === null ||
      typeof item['unitSellingPrice'] === 'number' && Number.isFinite(item['unitSellingPrice'])) &&
    (item['sellingPriceCurrencyCode'] === null || typeof item['sellingPriceCurrencyCode'] === 'string');
}

function cartLineKey(itemId: number, variantOptions: Record<string, string>): string {
  const normalizedOptions = Object.entries(variantOptions)
    .map(([name, value]) => [name.toLocaleLowerCase(), value.toLocaleLowerCase()] as const)
    .sort(([left], [right]) => left.localeCompare(right));
  return `${itemId}:${JSON.stringify(normalizedOptions)}`;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value);
}

function isStringRecord(value: unknown): value is Record<string, string> {
  return isRecord(value) && Object.values(value).every(item => typeof item === 'string');
}
