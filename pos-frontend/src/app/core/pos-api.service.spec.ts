import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { PosApiService, PosSettings } from './pos-api.service';

describe('PosApiService', () => {
  let api: PosApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [PosApiService, provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(PosApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify({ ignoreCancelled: true }));

  it('reports the resource that timed out while loading register data', () => {
    vi.useFakeTimers();
    try {
      let loadError: unknown;
      api.loadItems(1).subscribe({ error: error => loadError = error });

      expect(http.match(() => true)).toHaveLength(1);
      vi.advanceTimersByTime(30_000);

      expect(loadError).toBeInstanceOf(Error);
      if (loadError instanceof Error) {
        expect(loadError.message).toContain('Timed out loading inventory items');
      }
    } finally {
      vi.useRealTimers();
    }
  });

  it('loads saved register settings from the company API', () => {
    const settings: PosSettings = {
      warehouseId: 1,
      journalId: 2,
      accountingPeriodId: 3,
      revenueAccountId: 4,
      shippingRevenueAccountId: 4,
      receivableAccountId: 5,
      settlementAccountId: 6,
      cardSettlementAccountId: 7,
      bankTransferSettlementAccountId: 8,
      mobileWalletSettlementAccountId: 9,
      otherSettlementAccountId: 10,
      taxCodeId: null,
      taxAccountId: null,
      taxAccounts: [],
      inventoryAccountId: 11,
      costOfGoodsSoldAccountId: 12,
      loyaltyLiabilityAccountId: 13,
      loyaltyExpenseAccountId: 14,
    };
    let loaded: PosSettings | undefined;

    api.loadSettings(1).subscribe(value => loaded = value);
    http.expectOne({ method: 'GET', url: '/api/v1/companies/1/pos/settings' }).flush(settings);

    expect(loaded).toEqual(settings);
  });
});
