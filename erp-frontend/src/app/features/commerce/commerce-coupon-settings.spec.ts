import { TestBed } from '@angular/core/testing';
import { HotToastService } from '@ngxpert/hot-toast';
import { of } from 'rxjs';
import { AuthService } from '../../core/auth.service';
import { CommerceApiService } from './commerce-api.service';
import { CommerceCouponSettings } from './commerce-coupon-settings';

describe('CommerceCouponSettings', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [CommerceCouponSettings],
      providers: [
        { provide: AuthService, useValue: { companyId: () => null, updateCompanyId: () => {} } },
        { provide: CommerceApiService, useValue: { getCompanies: () => of([]) } },
        { provide: HotToastService, useValue: {} },
      ],
    });
  });

  function createSettings(): CommerceCouponSettings {
    return TestBed.createComponent(CommerceCouponSettings).componentInstance;
  }

  it('explains that a code is required instead of silently ignoring the add action', () => {
    const settings = createSettings();

    settings.addCoupon();

    expect(settings.storeSettingsForm.coupons).toHaveLength(0);
    expect(settings.couponError).toBe('Enter a coupon code before adding it.');
  });

  it('adds a normalized coupon to the pending list and resets the draft', () => {
    const settings = createSettings();
    settings.couponDraft.code = ' welcome10 ';

    settings.addCoupon();

    expect(settings.storeSettingsForm.coupons).toEqual([{
      code: 'WELCOME10',
      discountType: 'percentage',
      discountValue: 10,
      expiresOn: null,
      minimumSubtotal: 0,
      usageLimit: null,
    }]);
    expect(settings.couponDraft.code).toBe('');
    expect(settings.couponError).toBe('');
  });

  it('shows an error when the coupon code is already in the list', () => {
    const settings = createSettings();
    settings.storeSettingsForm.coupons = [{
      code: 'WELCOME10',
      discountType: 'percentage',
      discountValue: 10,
      expiresOn: null,
      minimumSubtotal: 0,
      usageLimit: null,
    }];
    settings.couponDraft.code = 'welcome10';

    settings.addCoupon();

    expect(settings.storeSettingsForm.coupons).toHaveLength(1);
    expect(settings.couponError).toBe('A coupon with this code already exists.');
  });
});
