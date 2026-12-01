import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { NEVER, Subject } from 'rxjs';
import { PosAuthService } from '../../core/pos-auth.service';
import { PosApiService, PosItem, PosSettings } from '../../core/pos-api.service';
import { PosNotificationService } from '../../core/pos-notification.service';
import { CounterPage } from './counter.page';

describe('CounterPage', () => {
  let fixture: ComponentFixture<CounterPage>;
  let itemsResult: Subject<PosItem[]>;
  let settingsResult: Subject<PosSettings>;
  let clearConfirmation = false;
  let clearConfirmationCount = 0;
  let infoMessages: string[];

  beforeEach(() => {
    itemsResult = new Subject<PosItem[]>();
    settingsResult = new Subject<PosSettings>();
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
            loadCompany: () => NEVER,
            getBalances: () => NEVER,
            loadSettings: () => settingsResult.asObservable(),
            loadCustomers: () => NEVER,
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
      sku: 'ITEM-1',
      name: 'Test item',
      baseUnitCode: 'EA',
      unitSellingPrice: 10,
      sellingPriceCurrencyCode: 'BDT',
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
    expect(fixture.nativeElement.querySelector('[aria-label="Current order"]')).not.toBeNull();
  });

  it('loads ERP register settings without showing setup controls or warnings in POS', () => {
    settingsResult.next({
      warehouseId: 1,
      journalId: 1,
      accountingPeriodId: 1,
      revenueAccountId: 1,
      receivableAccountId: 1,
      settlementAccountId: 1,
      cardSettlementAccountId: 1,
      bankTransferSettlementAccountId: 1,
      mobileWalletSettlementAccountId: 1,
      otherSettlementAccountId: 1,
      taxCodeId: null,
      taxAccountId: null,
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

  it('keeps the order when clearing is cancelled', async () => {
    const page = fixture.componentInstance;
    page.cart = [{ item: {
      id: 1,
      sku: 'ITEM-1',
      name: 'Test item',
      baseUnitCode: 'EA',
      unitSellingPrice: 10,
      sellingPriceCurrencyCode: 'BDT',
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
      sku: 'ITEM-1',
      name: 'Test item',
      baseUnitCode: 'EA',
      unitSellingPrice: 10,
      sellingPriceCurrencyCode: 'BDT',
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
