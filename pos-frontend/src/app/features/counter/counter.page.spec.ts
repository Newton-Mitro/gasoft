import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { NEVER, Subject, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { PosAuthService } from '../../core/pos-auth.service';
import { PosApiService, PosItem, PosQuote, PosSettings } from '../../core/pos-api.service';
import { PosNotificationService } from '../../core/pos-notification.service';
import { CounterPage } from './counter.page';

describe('CounterPage', () => {
  let fixture: ComponentFixture<CounterPage>;
  let itemsResult: Subject<PosItem[]>;
  let settingsResult: Subject<PosSettings>;
  let checkoutCall: ReturnType<typeof vi.fn>;
  let createCustomerCall: ReturnType<typeof vi.fn>;
  let stripePaymentCall: ReturnType<typeof vi.fn>;
  let quoteCall: ReturnType<typeof vi.fn>;
  let clearConfirmation = false;
  let clearConfirmationCount = 0;
  let infoMessages: string[];

  beforeEach(() => {
    itemsResult = new Subject<PosItem[]>();
    settingsResult = new Subject<PosSettings>();
    checkoutCall = vi.fn(() => NEVER);
    createCustomerCall = vi.fn(() => NEVER);
    stripePaymentCall = vi.fn(() => NEVER);
    quoteCall = vi.fn(() => NEVER);
    clearConfirmation = false;
    clearConfirmationCount = 0;
    infoMessages = [];

    TestBed.configureTestingModule({
      imports: [CounterPage],
      providers: [
        {
          provide: PosApiService,
          useValue: {
            loadItems: () => itemsResult.asObservable(),
            loadCategories: () => of([{ id: 2, code: 'FOOD', name: 'Food' }]),
            loadCompany: () => NEVER,
            getBalances: () => NEVER,
            loadSettings: () => settingsResult.asObservable(),
            loadCustomers: () => NEVER,
            createCustomer: createCustomerCall,
            quote: quoteCall,
            checkout: checkoutCall,
            startStripePayment: stripePaymentCall,
          },
        },
        {
          provide: PosAuthService,
          useValue: { companyId: () => 1, isAdministrator: () => false },
        },
        {
          provide: PosNotificationService,
          useValue: {
            confirm: () => {
              clearConfirmationCount += 1;
              return Promise.resolve(clearConfirmation);
            },
            info: (message: string) => infoMessages.push(message),
            success: () => {},
          },
        },
        provideRouter([]),
      ],
    });

    fixture = TestBed.createComponent(CounterPage);
    fixture.detectChanges();
  });

  it('keeps the current order visible while products are loading', () => {
    expect(fixture.componentInstance.loading).toBe(true);
    expect(fixture.componentInstance.companyLoading).toBe(true);
    expect(fixture.componentInstance.settingsLoading).toBe(true);
    expect(fixture.componentInstance.customersLoading).toBe(true);
    expect(fixture.componentInstance.stockLoading).toBe(true);
    expect(fixture.nativeElement.querySelector('.loading-products')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('.catalog')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('[aria-label="Current order"]')).not.toBeNull();
  });

  it('places POS page links in the header instead of showing the register/company status', () => {
    const header = fixture.nativeElement.querySelector('.topbar');
    expect(header.querySelector('.workspace-nav')).not.toBeNull();
    expect(header.querySelector('.topbar-center')).toBeNull();
    expect(header.querySelectorAll('.workspace-nav a')).toHaveLength(3);
    expect(header.querySelector('.workspace-nav')?.textContent).toContain('Sales invoices');
    expect(header.querySelector('.workspace-nav')?.textContent).not.toContain('Sales activity');
  });

  it('renders products after an async response while other data continues loading', async () => {
    fixture.autoDetectChanges();
    const items: PosItem[] = [{
      id: 1,
      categoryId: 2,
      sku: 'ITEM-1',
      name: 'Test item',
      description: 'A sample product description.',
      baseUnitCode: 'EA',
      unitSellingPrice: 10,
      sellingPriceCurrencyCode: 'BDT',
      imageUrl: '/api/v1/items/1/image/photo.jpg',
    }];
    itemsResult.next(items);
    itemsResult.complete();
    await fixture.whenStable();

    expect(fixture.componentInstance.loading).toBe(false);
    expect(fixture.componentInstance.companyLoading).toBe(true);
    expect(fixture.componentInstance.settingsLoading).toBe(true);
    expect(fixture.componentInstance.customersLoading).toBe(true);
    expect(fixture.nativeElement.querySelector('.loading-products')).toBeNull();
    expect(fixture.nativeElement.querySelector('.product-card')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('.product-image')?.getAttribute('src'))
      .toBe('/api/v1/items/1/image/photo.jpg');
    expect(fixture.nativeElement.querySelector('[aria-label="Current order"]')).not.toBeNull();

    fixture.nativeElement.querySelector('.product-details-button')?.click();
    fixture.detectChanges();
    expect(fixture.componentInstance.selectedItem).toEqual(items[0]);
    expect(fixture.nativeElement.querySelector('.product-detail-dialog')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('.product-detail-dialog img')?.getAttribute('src'))
      .toBe('/api/v1/items/1/image/photo.jpg');
    expect(fixture.nativeElement.querySelector('.product-detail-description')?.textContent)
      .toContain('A sample product description.');
    expect(fixture.nativeElement.querySelector('.product-detail-meta')?.textContent).toContain('Food');
  });

  it('filters catalog items by category and searches descriptions', () => {
    const page = fixture.componentInstance;
    page.items = [
      {
        id: 1,
        categoryId: 2,
        sku: 'COFFEE-1',
        name: 'Ground Coffee',
        description: 'Roasted coffee beans for espresso.',
        baseUnitCode: 'EA',
        unitSellingPrice: 10,
        sellingPriceCurrencyCode: 'BDT',
        imageUrl: null,
      },
      {
        id: 2,
        categoryId: 3,
        sku: 'PAPER-1',
        name: 'Copy Paper',
        description: 'White paper for office printers.',
        baseUnitCode: 'EA',
        unitSellingPrice: 5,
        sellingPriceCurrencyCode: 'BDT',
        imageUrl: null,
      },
    ];
    page.selectedCategoryId = 2;
    page.search = 'espresso';
    expect(page.filteredItems.map(item => item.id)).toEqual([1]);

    page.search = 'printer';
    expect(page.filteredItems).toEqual([]);
  });

  it('selects POS product options, tracks each combination separately, and sends them on checkout', () => {
    const page = fixture.componentInstance;
    configurePayment(page);
    page.cart = [];
    const item: PosItem = {
      id: 1,
      categoryId: 2,
      sku: 'SHIRT-1',
      name: 'T-shirt',
      description: null,
      baseUnitCode: 'EA',
      unitSellingPrice: 20,
      sellingPriceCurrencyCode: 'BDT',
      imageUrl: null,
      variantOptions: [
        { name: 'Size', values: ['S', 'M'] },
        { name: 'Color', values: ['Blue', 'Red'] },
      ],
    };
    page.items = [item];
    page.balances = [{ itemId: 1, warehouseId: 1, quantity: 2 }];

    page.addItem(item);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.variant-picker-dialog')).not.toBeNull();

    page.variantSelection = { Size: 'XL', Color: 'Blue' };
    page.confirmVariantSelection();
    expect(page.cart).toHaveLength(0);
    expect(page.variantItem).toBe(item);

    page.variantSelection = { Size: 'M', Color: 'Blue' };
    page.confirmVariantSelection();
    page.addItem(item);
    page.variantSelection = { Size: 'S', Color: 'Red' };
    page.confirmVariantSelection();

    expect(page.cart).toHaveLength(2);
    expect(page.cart.map(line => line.variantOptions)).toEqual([
      { Size: 'M', Color: 'Blue' },
      { Size: 'S', Color: 'Red' },
    ]);
    expect(page.canAddItem(item)).toBe(false);

    page.takePayment();

    expect(quoteCall).toHaveBeenCalledWith(1, expect.objectContaining({
      lines: [
        expect.objectContaining({
          itemId: 1,
          description: 'SHIRT-1 · T-shirt (Size: M, Color: Blue)',
          quantity: 1,
        }),
        expect.objectContaining({
          itemId: 1,
          description: 'SHIRT-1 · T-shirt (Size: S, Color: Red)',
          quantity: 1,
        }),
      ],
    }));
  });

  it('searches customers by number and limits large result lists', () => {
    const page = fixture.componentInstance;
    page.customers = Array.from({ length: 60 }, (_, index) => ({
      id: index + 1,
      partyNo: `C-${String(index + 1).padStart(4, '0')}`,
      displayName: `Customer ${index + 1}`,
      isCustomer: true,
    }));
    page.walkInCustomer = {
      id: 1000,
      partyNo: 'WALK-IN',
      displayName: 'Walk-in Customer',
      isCustomer: true,
    };
    page.customerSearch = 'C-0042';
    expect(page.filteredCustomers.map(customer => customer.id)).toEqual([42]);

    page.customerSearch = '';
    expect(page.filteredCustomers).toHaveLength(50);
    expect(page.hasMoreCustomerResults).toBe(true);
  });

  it('creates a customer and selects them for the current sale', () => {
    const page = fixture.componentInstance;
    const createdCustomer = {
      id: 55,
      partyNo: 'C-55',
      displayName: 'New Customer',
      isCustomer: true,
      email: 'new@example.test',
      phone: '555-0100',
    };
    createCustomerCall.mockReturnValue(of(createdCustomer));
    page.openNewCustomerForm();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('[name="newCustomerPartyNo"]')).toBeNull();
    expect(fixture.nativeElement.querySelector('.customer-dialog')?.textContent)
      .toContain('customer number will be assigned automatically');
    page.customerForm = {
      displayName: 'New Customer',
      email: 'new@example.test',
      phone: '555-0100',
    };

    page.saveNewCustomer();

    expect(createCustomerCall).toHaveBeenCalledWith({
      partyNo: null,
      displayName: 'New Customer',
      email: 'new@example.test',
      phone: '555-0100',
    });
    expect(page.selectedCustomerId).toBe(55);
    expect(page.selectedCustomer?.displayName).toBe('New Customer');
    expect(page.customerFormOpen).toBe(false);
  });

  it('loads ERP register settings without showing setup controls or warnings in POS', () => {
    settingsResult.next({
      warehouseId: 1,
      journalId: 1,
      accountingPeriodId: 1,
      revenueAccountId: 1,
      shippingRevenueAccountId: 1,
      receivableAccountId: 1,
      settlementAccountId: 1,
      cardSettlementAccountId: 1,
      bankTransferSettlementAccountId: 1,
      mobileWalletSettlementAccountId: 1,
      otherSettlementAccountId: 1,
      taxCodeId: null,
      taxAccountId: null,
      taxAccounts: [],
      inventoryAccountId: 1,
      costOfGoodsSoldAccountId: 1,
      loyaltyLiabilityAccountId: 1,
      loyaltyExpenseAccountId: 1,
      taxCalculationEnabled: true,
      loyaltyEnabled: true,
    });
    settingsResult.complete();
    fixture.detectChanges();

    expect(fixture.componentInstance.settingsLoaded).toBe(true);
    expect(fixture.nativeElement.querySelector('[aria-label="Register settings"]')).toBeNull();
    expect(fixture.nativeElement.querySelector('.settings-dialog')).toBeNull();
    expect(fixture.nativeElement.textContent).not.toContain('Register setup is incomplete');
  });

  it('blocks checkout and explains when required POS register settings are missing', () => {
    const page = fixture.componentInstance;
    page.settingsLoaded = true;
    page.settings = { ...page.settings, revenueAccountId: null };
    fixture.detectChanges();

    expect(page.registerSetupComplete).toBe(false);
    expect(page.canCheckout).toBe(false);
    expect(fixture.nativeElement.querySelector('.register-setup-warning')?.textContent)
      .toContain('ERP Settings > POS Register');

    page.takePayment();

    expect(page.error).toContain('ERP Settings > POS Register');
    expect(quoteCall).not.toHaveBeenCalled();
  });

  it('shows validation details returned by the POS quote endpoint', () => {
    const page = fixture.componentInstance;
    configurePayment(page);
    page.balances = [{ itemId: 1, warehouseId: 1, quantity: 10 }];
    quoteCall.mockReturnValue(throwError(() => ({
      error: {
        title: 'One or more validation errors occurred.',
        errors: { lines: ['Tax code 2001 requires an active company registration.'] },
      },
    })));

    page.takePayment();
    fixture.detectChanges();

    expect(page.error).toBe('Tax code 2001 requires an active company registration.');
    expect(fixture.nativeElement.querySelector('[role="alert"]')?.textContent)
      .toContain('active company registration');
  });

  it('offers physical register methods and excludes online gateways from choices', () => {
    const page = fixture.componentInstance;
    page.quote = paymentQuote(100);
    page.paymentOpen = true;
    fixture.detectChanges();

    expect(page.paymentMethod).toBe('Cash');
    expect(page.paymentMethods).toEqual([
      'Cash',
      'Card',
      'Bank transfer',
      'Mobile wallet',
      'Other',
    ]);
    expect(fixture.nativeElement.querySelector('.method-grid')?.textContent).toContain('Card swipe');
    expect(fixture.nativeElement.querySelector('.method-grid')?.textContent).not.toContain('Stripe');
    expect(fixture.nativeElement.querySelector('.method-grid')?.textContent).not.toContain('SSLCOMMERZ');

    page.startSplitPayment();
    fixture.detectChanges();
    expect(page.splitTenders).toEqual([
      { method: 'Cash', amount: 100 },
      { method: 'Card', amount: 0 },
    ]);
    expect(page.splitPaymentMethods).toEqual([
      'Cash',
      'Card',
      'Bank transfer',
      'Mobile wallet',
      'Other',
    ]);
  });

  it('submits each split tender with its settlement account', () => {
    const page = fixture.componentInstance;
    configurePayment(page);
    page.paymentMode = 'split';
    page.splitTenders = [
      { method: 'Card', amount: 60, externalReference: 'TERM-42' },
      { method: 'Bank transfer', amount: 40, externalReference: 'BANK-9' },
    ];

    page.chargeCustomer();

    expect(checkoutCall).toHaveBeenCalledWith(1, expect.objectContaining({
      tenders: [
        { method: 'Card', amount: 60, settlementAccountId: 17, externalReference: 'TERM-42' },
        { method: 'Bank transfer', amount: 40, settlementAccountId: 18, externalReference: 'BANK-9' },
      ],
    }));
  });

  it('records a physical card swipe against the card settlement account', () => {
    const page = fixture.componentInstance;
    configurePayment(page);
    page.paymentMethod = 'Card';
    page.paymentAmount = 100;
    page.paymentReference = 'TERM-ONE-42';
    page.paymentOpen = true;
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.payment-reference-field')?.textContent)
      .toContain('Reference / Transaction ID');
    page.chargeCustomer();

    expect(checkoutCall).toHaveBeenCalledWith(1, expect.objectContaining({
      tenders: [{
        method: 'Card',
        amount: 100,
        settlementAccountId: 17,
        externalReference: 'TERM-ONE-42',
      }],
    }));
  });

  it('shows the selected customer number and contact details in payment', () => {
    const page = fixture.componentInstance;
    configurePayment(page);
    page.customers = [{
      id: 9,
      partyNo: 'CUST-009',
      displayName: 'Alex Customer',
      isCustomer: true,
      phone: '+880 1700 000000',
      email: 'alex@example.com',
    }];
    page.selectedCustomerId = 9;
    page.paymentOpen = true;
    fixture.detectChanges();

    const details = fixture.nativeElement.querySelector('.payment-customer-card')?.textContent ?? '';
    expect(details).toContain('Alex Customer');
    expect(details).toContain('CUST-009');
    expect(details).toContain('+880 1700 000000');
    expect(details).toContain('alex@example.com');
  });

  it('calculates and displays change for a cash overpayment while recording only the amount due', () => {
    const page = fixture.componentInstance;
    configurePayment(page);
    page.paymentOpen = true;
    page.paymentAmount = 125;
    checkoutCall.mockReturnValue(of({
      invoice: {
        id: 1,
        invoiceNumber: 'POS-TEST',
        grandTotal: 100,
        currencyCode: 'BDT',
        lines: [],
      },
      payments: [{ id: 1, paymentNumber: 'PAY-TEST', paymentMethod: 'Cash', amount: 100 }],
      discountAmount: 0,
      pointsRedeemed: 0,
      pointsRedemptionAmount: 0,
      pointsEarned: 0,
      pointsBalance: 0,
    }));
    fixture.detectChanges();

    expect(page.cashChangeDue).toBe(25);
    expect(fixture.nativeElement.querySelector('.payment-reference-field')).toBeNull();
    expect(fixture.nativeElement.querySelector('.amount-field')?.textContent).toContain('Cash received');
    expect(fixture.nativeElement.querySelector('.cash-change')?.textContent).toContain('Change due');

    page.chargeCustomer();
    fixture.detectChanges();

    expect(checkoutCall).toHaveBeenCalledWith(1, expect.objectContaining({
      tenders: [{ method: 'Cash', amount: 100, settlementAccountId: 16 }],
    }));
    expect(page.lastCashReceived).toBe(125);
    expect(page.lastCashChangeDue).toBe(25);
    expect(fixture.nativeElement.querySelector('.receipt-dialog')?.textContent).toContain('Change due');
  });

  it('rejects a cash amount below the amount due', () => {
    const page = fixture.componentInstance;
    configurePayment(page);
    page.paymentAmount = 90;

    page.chargeCustomer();

    expect(checkoutCall).not.toHaveBeenCalled();
    expect(page.error).toContain('Cash received must cover the amount due');
  });

  it('charges only the Stripe portion while submitting other split tenders with the sale', () => {
    const page = fixture.componentInstance;
    configurePayment(page);
    page.paymentMode = 'split';
    page.splitTenders = [
      { method: 'Bank transfer', amount: 60 },
      { method: 'Stripe', amount: 40 },
    ];

    page.chargeCustomer();

    expect(stripePaymentCall).toHaveBeenCalledWith(1, expect.objectContaining({
      stripeAmount: 40,
      sale: expect.objectContaining({
        tenders: [{ method: 'Bank transfer', amount: 60, settlementAccountId: 18 }],
      }),
    }));
    expect(checkoutCall).not.toHaveBeenCalled();
  });

  it('uses cash as the default after returning from split payment', () => {
    const page = fixture.componentInstance;
    page.paymentMode = 'split';
    page.splitTenders = [];

    page.useSinglePayment();

    expect(page.paymentMethod).toBe('Cash');
  });

  it('only shows installment checkout when a named customer is selected', () => {
    expect(fixture.nativeElement.querySelector('.installment-toggle')).toBeNull();
  });

  it('submits installment terms and charges only the down payment', () => {
    const page = fixture.componentInstance;
    configurePayment(page);
    page.customers = [{
      id: 9,
      partyNo: 'C-9',
      displayName: 'Installment customer',
      isCustomer: true,
    }];
    page.selectedCustomerId = 9;
    page.quote = paymentQuote(100);
    page.installmentPlanEnabled = true;
    page.downPaymentAmount = 20;
    page.installmentCount = 4;
    page.installmentCadence = 'Weekly';
    page.syncPaymentAmount();

    page.chargeCustomer();

    expect(checkoutCall).toHaveBeenCalledWith(1, expect.objectContaining({
      tenders: [{ method: 'Cash', amount: 20, settlementAccountId: 16 }],
      installmentSale: {
        downPaymentAmount: 20,
        installmentCount: 4,
        cadence: 'Weekly',
      },
    }));
  });

  it('submits a zero-down-payment installment sale without a payment tender', () => {
    const page = fixture.componentInstance;
    configurePayment(page);
    page.customers = [{
      id: 9,
      partyNo: 'C-9',
      displayName: 'Installment customer',
      isCustomer: true,
    }];
    page.selectedCustomerId = 9;
    page.quote = paymentQuote(100);
    page.installmentPlanEnabled = true;
    page.downPaymentAmount = 0;
    page.installmentCount = 4;

    page.chargeCustomer();

    expect(checkoutCall).toHaveBeenCalledWith(1, expect.objectContaining({
      tenders: [],
      installmentSale: expect.objectContaining({ downPaymentAmount: 0 }),
    }));
  });

  it('rejects split tenders that do not exactly cover the amount due', () => {
    const page = fixture.componentInstance;
    configurePayment(page);
    page.paymentMode = 'split';
    page.splitTenders = [
      { method: 'Cash', amount: 60 },
      { method: 'Card', amount: 39 },
    ];

    page.chargeCustomer();

    expect(checkoutCall).not.toHaveBeenCalled();
    expect(page.error).toContain('add up to the exact amount due');
  });

  it('keeps the order when clearing is cancelled', async () => {
    const page = fixture.componentInstance;
    page.cart = [{ item: {
      id: 1,
      categoryId: 1,
      sku: 'ITEM-1',
      name: 'Test item',
      description: null,
      baseUnitCode: 'EA',
      unitSellingPrice: 10,
      sellingPriceCurrencyCode: 'BDT',
      imageUrl: null,
    }, quantity: 2, variantOptions: {} }];
    page.discountType = 'Percentage';
    page.discountValue = 10;

    await page.clearOrder();

    expect(clearConfirmationCount).toBe(1);
    expect(page.cart).toHaveLength(1);
    expect(page.discountType).toBe('Percentage');
    expect(page.discountValue).toBe(10);
    expect(infoMessages).toEqual([]);
  });

  it('clears the order after confirmation', async () => {
    const page = fixture.componentInstance;
    clearConfirmation = true;
    page.cart = [{ item: {
      id: 1,
      categoryId: 1,
      sku: 'ITEM-1',
      name: 'Test item',
      description: null,
      baseUnitCode: 'EA',
      unitSellingPrice: 10,
      sellingPriceCurrencyCode: 'BDT',
      imageUrl: null,
    }, quantity: 1, variantOptions: {} }];
    page.discountType = 'Fixed';
    page.discountValue = 5;

    await page.clearOrder();

    expect(page.cart).toEqual([]);
    expect(page.discountType).toBe('None');
    expect(page.discountValue).toBe(0);
    expect(infoMessages).toEqual(['Current order cleared.']);
  });
});

function configurePayment(page: CounterPage): void {
  page.settings = {
    warehouseId: 1,
    journalId: 2,
    accountingPeriodId: 3,
    revenueAccountId: 4,
    shippingRevenueAccountId: 4,
    receivableAccountId: 5,
    settlementAccountId: 16,
    cardSettlementAccountId: 17,
    bankTransferSettlementAccountId: 18,
    mobileWalletSettlementAccountId: 19,
    otherSettlementAccountId: 20,
    taxCodeId: null,
    taxAccountId: null,
    taxAccounts: [],
    inventoryAccountId: 21,
    costOfGoodsSoldAccountId: 22,
    loyaltyLiabilityAccountId: 23,
    loyaltyExpenseAccountId: 24,
    taxCalculationEnabled: true,
    loyaltyEnabled: true,
  };
  page.settingsLoaded = true;
  page.currencyCode = 'BDT';
  page.walkInCustomer = {
    id: 8,
    partyNo: 'WALK-IN',
    displayName: 'Walk-in customer',
    isCustomer: true,
  };
  page.selectedCustomerId = 8;
  page.cart = [{
    item: {
      id: 1,
      categoryId: 1,
      sku: 'ITEM-1',
      name: 'Test item',
      description: null,
      baseUnitCode: 'EA',
      unitSellingPrice: 100,
      sellingPriceCurrencyCode: 'BDT',
      imageUrl: null,
    },
    quantity: 1,
    variantOptions: {},
  }];
  page.quote = paymentQuote(100);
}

function paymentQuote(amountDue: number): PosQuote {
  return {
    subtotal: amountDue,
    discountAmount: 0,
    netTotal: amountDue,
    taxTotal: 0,
    grandTotal: amountDue,
    amountDue,
    availablePoints: 0,
    pointsRedeemed: 0,
    pointsRedemptionAmount: 0,
    pointsEarned: 0,
  };
}
