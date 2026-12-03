import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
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
  let stripePaymentCall: ReturnType<typeof vi.fn>;
  let quoteCall: ReturnType<typeof vi.fn>;
  let clearConfirmation = false;
  let clearConfirmationCount = 0;
  let infoMessages: string[];

  beforeEach(() => {
    itemsResult = new Subject<PosItem[]>();
    settingsResult = new Subject<PosSettings>();
    checkoutCall = vi.fn(() => NEVER);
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
            quote: quoteCall,
            checkout: checkoutCall,
            startStripePayment: stripePaymentCall,
          },
        },
        {
          provide: PosAuthService,
          useValue: { companyId: () => 1 },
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
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } },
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

  it('starts split payment with register and Stripe methods, but not SSLCOMMERZ', () => {
    const page = fixture.componentInstance;
    page.quote = paymentQuote(100);
    page.paymentOpen = true;
    page.paymentMethod = 'SSLCOMMERZ';

    page.startSplitPayment();
    fixture.detectChanges();

    expect(page.splitTenders).toEqual([
      { method: 'Cash', amount: 100 },
      { method: 'Card', amount: 0 },
    ]);
    expect(fixture.nativeElement.textContent).not.toContain('SSLCOMMERZ');
    expect(fixture.nativeElement.querySelectorAll('.split-tender-row')).toHaveLength(2);
    expect(page.splitPaymentMethods).toContain('Stripe');
  });

  it('submits each split tender with its settlement account', () => {
    const page = fixture.componentInstance;
    configurePayment(page);
    page.paymentMode = 'split';
    page.splitTenders = [
      { method: 'Cash', amount: 60 },
      { method: 'Card', amount: 40 },
    ];

    page.chargeCustomer();

    expect(checkoutCall).toHaveBeenCalledWith(1, expect.objectContaining({
      tenders: [
        { method: 'Cash', amount: 60, settlementAccountId: 16 },
        { method: 'Card', amount: 40, settlementAccountId: 17 },
      ],
    }));
  });

  it('charges only the Stripe portion while submitting other split tenders with the sale', () => {
    const page = fixture.componentInstance;
    configurePayment(page);
    page.paymentMode = 'split';
    page.splitTenders = [
      { method: 'Cash', amount: 60 },
      { method: 'Stripe', amount: 40 },
    ];

    page.chargeCustomer();

    expect(stripePaymentCall).toHaveBeenCalledWith(1, expect.objectContaining({
      stripeAmount: 40,
      sale: expect.objectContaining({
        tenders: [{ method: 'Cash', amount: 60, settlementAccountId: 16 }],
      }),
    }));
    expect(checkoutCall).not.toHaveBeenCalled();
  });

  it('prevents combining a manual card tender with Stripe', () => {
    const page = fixture.componentInstance;
    page.quote = paymentQuote(100);
    page.splitTenders = [
      { method: 'Card', amount: 60 },
      { method: 'Stripe', amount: 40 },
    ];

    expect(page.splitPaymentBalanced).toBe(false);
    expect(page.splitBalanceMessage).toContain('Stripe is recorded as the card tender');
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
    }, quantity: 2 }];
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
    }, quantity: 1 }];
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
