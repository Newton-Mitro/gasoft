import { NEVER, of } from 'rxjs';
import { TestBed } from '@angular/core/testing';
import { FormValidationService } from '../../../../shared/services/form-validation.service';
import { NotificationService } from '../../../../shared/services/notification.service';
import { InventoryBalance } from '../../../inventory/balances/inventory-balance.model';
import { Item } from '../../../inventory/items/item.model';
import { Party } from '../../parties/party.model';
import { PosPageComponent } from './pos.page';

describe('PosPageComponent checkout validation', () => {
  let validation: FormValidationService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        {
          provide: NotificationService,
          useValue: { success: vi.fn(), error: vi.fn() },
        },
      ],
    });
    validation = TestBed.inject(FormValidationService);
  });

  it('opens the setup tab when the company has not completed POS setup', () => {
    const page = TestBed.runInInjectionContext(
      () =>
        new PosPageComponent(
          {
            get: vi.fn(() => of([
              { id: 1, functionalCurrencyCode: 'USD', legalName: 'Test company' },
            ])),
          } as never,
          { companyId: () => 1, isAdministrator: () => true } as never,
          { getAll: () => of([]) } as never,
          { getAll: () => of([]) } as never,
          { getAll: () => of([]), getWalkInCustomer: () => of(null) } as never,
          {
            getOptions: () => of([]),
            getAccountingPeriodOptions: () => of([]),
            getAccountOptionsByType: () => of([]),
          } as never,
          {
            getSettings: () => of({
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
            }),
          } as never,
          { markForCheck: vi.fn() } as never,
        ),
    );

    page.ngOnInit();

    expect(page.activeTab).toBe('setup');
  });

  it('marks missing customer, cart, and required accounting selections', () => {
    const checkout = vi.fn();
    const page = createPage(checkout);

    page.checkout();

    expect(checkout).not.toHaveBeenCalled();
    expect(validation.messagesFor('partyId')).toEqual(['Select a customer.']);
    expect(validation.messagesFor('cart')).toEqual(['Add at least one item to the sale.']);
    expect(validation.messagesFor('warehouseId')).toEqual(['Select a warehouse.']);
  });

  it('blocks checkout when the selected open period does not include today', () => {
    const checkout = vi.fn();
    const page = createPage(checkout);
    page.accountingPeriodId = 4;
    page.accountingPeriods = [{
      label: 'Future period · Open',
      value: 4,
      startsOn: '9999-01-01',
      endsOn: '9999-12-31',
      status: 'Open',
    }];
    page.options['periods'] = [{ value: 4, label: 'Future period · Open' }];

    page.checkout();

    expect(checkout).not.toHaveBeenCalled();
    expect(validation.messagesFor('accountingPeriodId')).toEqual([
      'The selected open accounting period does not include today’s sale date. Choose the period that contains today.',
    ]);
  });

  it('accepts a walk-in customer for checkout', () => {
    const page = createPage(vi.fn());
    page.walkInCustomer = { id: 19, isCustomer: true } as Party;
    page.partyId = 19;

    page.checkout();

    expect(validation.messagesFor('partyId')).toEqual([]);
  });

  it('prefills the configured company selling price when adding an item', () => {
    const page = createPage(vi.fn());
    page.functionalCurrencyCode = 'USD';
    page.balances = [{ itemId: 11, warehouseId: 2, quantity: 3 } as InventoryBalance];
    const item = {
      id: 11,
      sku: 'SKU-11',
      name: 'Item',
      unitSellingPrice: 12.5,
      sellingPriceCurrencyCode: 'USD',
    } as Item;

    page.addItem(item);

    expect(page.cart).toEqual([{ item, quantity: 1, unitPrice: 12.5 }]);
  });

  it('does not add an item without a configured selling price', () => {
    const page = createPage(vi.fn());
    page.functionalCurrencyCode = 'USD';
    const item = {
      id: 11,
      name: 'Item',
      unitSellingPrice: null,
      sellingPriceCurrencyCode: 'USD',
    } as Item;

    page.addItem(item);

    expect(page.cart).toEqual([]);
    expect(page.notifications.error).toHaveBeenCalledWith(
      'Set a selling price for Item in Inventory items before selling it.',
    );
  });

  it('moves from the cart to payment details when continuing with items', () => {
    const page = createPage(vi.fn());
    page.cart = [{ item: { id: 11 } as Item, quantity: 1, unitPrice: 12 }];

    page.continueToPayment();

    expect(page.checkoutStep).toBe(2);
  });

  it('uses the register selections when building a checkout request', () => {
    const checkout = vi.fn(() => NEVER);
    const page = createPage(checkout);
    page.walkInCustomer = { id: 19, isCustomer: true } as Party;
    page.partyId = 19;
    page.warehouseId = 2;
    page.journalId = 3;
    page.accountingPeriodId = 4;
    page.revenueAccountId = 5;
    page.receivableAccountId = 6;
    page.settlementAccountId = 7;
    page.inventoryAccountId = 8;
    page.costOfGoodsSoldAccountId = 9;
    page.options = {
      warehouses: [{ value: 2, label: 'Main warehouse' }],
      journals: [{ value: 3, label: 'Sales journal' }],
      periods: [{ value: 4, label: 'Open period' }],
      revenueAccounts: [{ value: 5, label: 'Sales revenue' }],
      assetAccounts: [
        { value: 6, label: 'Receivables' },
        { value: 7, label: 'Cash' },
        { value: 8, label: 'Inventory' },
        { value: 10, label: 'Card' },
        { value: 11, label: 'Bank' },
        { value: 12, label: 'Wallet' },
        { value: 13, label: 'Other' },
      ],
      expenseAccounts: [{ value: 9, label: 'Cost of goods sold' }],
      taxCodes: [],
      taxAccounts: [{ value: 14, label: 'Loyalty liability' }],
    };
    page.cardSettlementAccountId = 10;
    page.bankTransferSettlementAccountId = 11;
    page.mobileWalletSettlementAccountId = 12;
    page.otherSettlementAccountId = 13;
    page.loyaltyLiabilityAccountId = 14;
    page.loyaltyExpenseAccountId = 15;
    page.options['expenseAccounts'] = [
      { value: 9, label: 'Cost of goods sold' },
      { value: 15, label: 'Loyalty expense' },
    ];
    page.balances = [{ itemId: 11, warehouseId: 2, quantity: 3 } as InventoryBalance];
    page.cart = [{
      item: {
        id: 11,
        sku: 'SKU-11',
        name: 'Item',
        unitSellingPrice: 12,
        sellingPriceCurrencyCode: 'USD',
      } as Item,
      quantity: 1,
      unitPrice: 12,
    }];
    page.functionalCurrencyCode = 'USD';

    page.reviewPayment();
    expect(page.checkoutStep).toBe(3);
    page.checkout();

    expect(checkout).toHaveBeenCalledWith(expect.objectContaining({
      warehouseId: 2,
      journalId: 3,
      accountingPeriodId: 4,
      settlementAccountId: 7,
      loyaltyLiabilityAccountId: 14,
      loyaltyExpenseAccountId: 15,
      tenders: [{ method: 'Cash', amount: 12, settlementAccountId: 7 }],
    }));
  });

  it('saves complete register selections as company defaults for administrators', () => {
    const settings = {
      warehouseId: 2,
      journalId: 3,
      accountingPeriodId: 4,
      revenueAccountId: 5,
      receivableAccountId: 6,
      settlementAccountId: 7,
      taxCodeId: null,
      taxAccountId: null,
      inventoryAccountId: 8,
      costOfGoodsSoldAccountId: 9,
      cardSettlementAccountId: 10,
      bankTransferSettlementAccountId: 11,
      mobileWalletSettlementAccountId: 12,
      otherSettlementAccountId: 13,
      loyaltyLiabilityAccountId: 14,
      loyaltyExpenseAccountId: 15,
    };
    const saveSettings = vi.fn(() => of(settings));
    const page = createPage(vi.fn(), true, saveSettings);
    page.options = {
      warehouses: [{ value: 2, label: 'Main warehouse' }],
      journals: [{ value: 3, label: 'Sales journal' }],
      periods: [{ value: 4, label: 'Open period' }],
      revenueAccounts: [{ value: 5, label: 'Sales revenue' }],
      assetAccounts: [
        { value: 6, label: 'Receivables' },
        { value: 7, label: 'Cash' },
        { value: 8, label: 'Inventory' },
        { value: 10, label: 'Card' },
        { value: 11, label: 'Bank' },
        { value: 12, label: 'Wallet' },
        { value: 13, label: 'Other' },
      ],
      expenseAccounts: [
        { value: 9, label: 'Cost of goods sold' },
        { value: 15, label: 'Loyalty expense' },
      ],
      taxCodes: [],
      taxAccounts: [{ value: 14, label: 'Loyalty liability' }],
    };
    Object.assign(page, settings);

    page.saveCompanyDefaults();

    expect(saveSettings).toHaveBeenCalledWith(settings);
    expect(page.savingSettings).toBe(false);
    expect(page.hasUnsavedSettings).toBe(false);
    expect(page.notifications.success).toHaveBeenCalledWith('Company POS defaults saved.');
  });

  it('does not allow non-administrators to save company defaults', () => {
    const saveSettings = vi.fn();
    const page = createPage(vi.fn(), false, saveSettings);

    page.saveCompanyDefaults();

    expect(saveSettings).not.toHaveBeenCalled();
    expect(page.setupError).toBe('Only company administrators can save POS defaults.');
  });

  it('rejects quantities above warehouse stock and invalid unit prices', () => {
    const checkout = vi.fn();
    const page = createPage(checkout);
    page.customers = [{ id: 7 } as Party];
    page.partyId = 7;
    page.warehouseId = 2;
    page.journalId = 3;
    page.accountingPeriodId = 4;
    page.revenueAccountId = 5;
    page.receivableAccountId = 6;
    page.settlementAccountId = 7;
    page.inventoryAccountId = 8;
    page.costOfGoodsSoldAccountId = 9;
    page.balances = [{ itemId: 11, warehouseId: 2, quantity: 2 } as InventoryBalance];
    page.functionalCurrencyCode = 'USD';
    page.cart = [{
      item: {
        id: 11,
        unitSellingPrice: 12,
        sellingPriceCurrencyCode: 'USD',
      } as Item,
      quantity: 3,
      unitPrice: -1,
    }];

    page.checkout();

    expect(checkout).not.toHaveBeenCalled();
    expect(validation.messagesFor('lines[0].quantity')).toEqual([
      'Quantity cannot exceed the 2 units available in the selected warehouse.',
    ]);
    expect(validation.messagesFor('lines[0].unitPrice')).toEqual([
      'Enter a valid unit price of zero or more.',
    ]);
  });

  it('rejects a cart item without a configured company selling price', () => {
    const checkout = vi.fn();
    const page = createPage(checkout);
    page.customers = [{ id: 7 } as Party];
    page.partyId = 7;
    page.functionalCurrencyCode = 'USD';
    page.cart = [{
      item: {
        id: 11,
        unitSellingPrice: null,
        sellingPriceCurrencyCode: 'USD',
      } as Item,
      quantity: 1,
      unitPrice: 10,
    }];

    page.checkout();

    expect(checkout).not.toHaveBeenCalled();
    expect(validation.messagesFor('lines[0].unitPrice')).toEqual([
      'Configure a selling price in the selected company currency before checkout.',
    ]);
  });

  function createPage(
    checkout: ReturnType<typeof vi.fn>,
    isAdministrator = false,
    saveSettings: ReturnType<typeof vi.fn> = vi.fn(() => NEVER),
  ): PosPageComponent {
    const page = TestBed.runInInjectionContext(
      () =>
        new PosPageComponent(
          {} as never,
          { isAdministrator: () => isAdministrator } as never,
          {} as never,
          {} as never,
          {} as never,
          {} as never,
          {
            checkout,
            saveSettings,
            quote: vi.fn(() => of({
              subtotal: 12,
              discountAmount: 0,
              netTotal: 12,
              taxTotal: 0,
              grandTotal: 12,
              availablePoints: 0,
              pointsRedeemed: 0,
              pointsRedemptionAmount: 0,
              amountDue: 12,
              pointsEarned: 0,
            })),
          } as never,
          { markForCheck: vi.fn() } as never,
        ),
    );
    page.accountingPeriods = [{
      label: 'Open period',
      value: 4,
      startsOn: '1900-01-01',
      endsOn: '9999-12-31',
      status: 'Open',
    }];
    return page;
  }
});
