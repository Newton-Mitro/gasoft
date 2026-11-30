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

  it('reports a timeout if saving register settings does not return', () => {
    vi.useFakeTimers();
    try {
      let saveError: unknown;
      api.saveSettings(1, emptySettings).subscribe({ error: error => saveError = error });

      http.expectOne({ method: 'PUT', url: '/api/v1/companies/1/pos/settings' });
      vi.advanceTimersByTime(30_000);

      expect(saveError).toBeInstanceOf(Error);
      if (saveError instanceof Error) {
        expect(saveError.message).toContain('Timed out saving register settings');
      }
    } finally {
      vi.useRealTimers();
    }
  });
});

const emptySettings: PosSettings = {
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
