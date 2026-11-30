import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { NEVER, Subject } from 'rxjs';
import { PosAuthService } from '../../core/pos-auth.service';
import { PosApiService, PosItem } from '../../core/pos-api.service';
import { CounterPage } from './counter.page';

describe('CounterPage', () => {
  let fixture: ComponentFixture<CounterPage>;
  let itemsResult: Subject<PosItem[]>;

  beforeEach(() => {
    itemsResult = new Subject<PosItem[]>();

    TestBed.configureTestingModule({
      imports: [CounterPage],
      providers: [
        {
          provide: PosApiService,
          useValue: {
            loadItems: () => itemsResult.asObservable(),
            loadCompany: () => NEVER,
            getBalances: () => NEVER,
            loadSetupOptions: () => NEVER,
            loadCustomers: () => NEVER,
          },
        },
        {
          provide: PosAuthService,
          useValue: { companyId: () => 1, isAdministrator: () => true },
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
    expect(fixture.componentInstance.setupLoading).toBe(true);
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
    expect(fixture.componentInstance.setupLoading).toBe(true);
    expect(fixture.componentInstance.customersLoading).toBe(true);
    expect(fixture.nativeElement.querySelector('.loading-products')).toBeNull();
    expect(fixture.nativeElement.querySelector('.product-card')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('[aria-label="Current order"]')).not.toBeNull();
  });
});
