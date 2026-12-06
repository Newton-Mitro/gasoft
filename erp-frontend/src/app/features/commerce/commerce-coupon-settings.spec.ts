import { TestBed } from '@angular/core/testing';
import { HotToastService } from '@ngxpert/hot-toast';
import { of } from 'rxjs';
import { AuthService } from '../../core/auth.service';
import { NotificationService } from '../../shared/services/notification.service';
import { CommerceApiService, CommerceCoupon, Company } from './commerce-api.service';
import { CommerceCouponSettings } from './commerce-coupon-settings';

describe('CommerceCouponSettings', () => {
  let api: {
    getCompanies: ReturnType<typeof vi.fn>;
    getCompany: ReturnType<typeof vi.fn>;
    getCommerceCouponsPage: ReturnType<typeof vi.fn>;
    createCommerceCoupon: ReturnType<typeof vi.fn>;
    updateCommerceCoupon: ReturnType<typeof vi.fn>;
    deleteCommerceCoupon: ReturnType<typeof vi.fn>;
    saveCommerceStoreSettings: ReturnType<typeof vi.fn>;
  };
  let notifications: { confirm: ReturnType<typeof vi.fn> };
  let toast: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn> };
  const company: Company = {
    id: 42,
    code: 'ACME',
    legalName: 'Acme',
    functionalCurrencyCode: 'USD',
  };

  beforeEach(() => {
    api = {
      getCompanies: vi.fn(() => of([company])),
      getCompany: vi.fn(() => of(company)),
      getCommerceCouponsPage: vi.fn((_companyId: number, page: number, pageSize: number) =>
        of({ items: [], page, pageSize, totalCount: 0, totalPages: 0 })),
      createCommerceCoupon: vi.fn((_: number, coupon: CommerceCoupon) => of(coupon)),
      updateCommerceCoupon: vi.fn((_: number, __: string, coupon: CommerceCoupon) => of(coupon)),
      deleteCommerceCoupon: vi.fn(() => of(void 0)),
      saveCommerceStoreSettings: vi.fn(),
    };
    notifications = { confirm: vi.fn().mockResolvedValue(true) };
    toast = { success: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [CommerceCouponSettings],
      providers: [
        { provide: AuthService, useValue: { companyId: () => null, updateCompanyId: () => {} } },
        { provide: CommerceApiService, useValue: api },
        { provide: NotificationService, useValue: notifications },
        { provide: HotToastService, useValue: toast },
      ],
    });
  });

  function createSettings(): CommerceCouponSettings {
    return TestBed.createComponent(CommerceCouponSettings).componentInstance;
  }

  it('explains that a code is required instead of silently ignoring the save action', () => {
    const settings = createSettings();

    settings.saveCoupon();

    expect(settings.couponError).toBe('Enter a coupon code before adding it.');
    expect(api.createCommerceCoupon).not.toHaveBeenCalled();
  });

  it('opens the create dialog with a fresh coupon draft', () => {
    const fixture = TestBed.createComponent(CommerceCouponSettings);
    fixture.detectChanges();
    const dialog = fixture.nativeElement.querySelector('dialog') as HTMLDialogElement;
    const showModal = vi.fn();
    Object.defineProperty(dialog, 'showModal', { value: showModal });

    fixture.componentInstance.openCreateCouponDialog();

    expect(showModal).toHaveBeenCalled();
    expect(fixture.componentInstance.editingOriginalCode).toBeNull();
    expect(fixture.componentInstance.couponDraft.code).toBe('');
  });

  it('opens edit with a copy of the selected coupon', () => {
    const fixture = TestBed.createComponent(CommerceCouponSettings);
    fixture.detectChanges();
    const dialog = fixture.nativeElement.querySelector('dialog') as HTMLDialogElement;
    const showModal = vi.fn();
    Object.defineProperty(dialog, 'showModal', { value: showModal });
    const coupon: CommerceCoupon = {
      code: 'WELCOME10',
      discountType: 'percentage',
      discountValue: 10,
      expiresOn: null,
      minimumSubtotal: 0,
      usageLimit: null,
    };

    fixture.componentInstance.openEditCouponDialog({ originalCode: 'WELCOME10', coupon });
    fixture.componentInstance.couponDraft.code = 'CHANGED';

    expect(showModal).toHaveBeenCalled();
    expect(fixture.componentInstance.editingOriginalCode).toBe('WELCOME10');
    expect(coupon.code).toBe('WELCOME10');
  });

  it('creates a normalized coupon through the API and refreshes the last server page', () => {
    const settings = createSettings();
    settings.company = company;
    settings.couponDraft.code = ' welcome10 ';
    settings.totalCouponCount = 25;
    api.getCommerceCouponsPage.mockReturnValue(of({
      items: [],
      page: 2,
      pageSize: 25,
      totalCount: 26,
      totalPages: 2,
    }));

    settings.saveCoupon();

    expect(api.createCommerceCoupon).toHaveBeenCalledWith(42, {
      code: 'WELCOME10',
      discountType: 'percentage',
      discountValue: 10,
      expiresOn: null,
      minimumSubtotal: 0,
      usageLimit: null,
    });
    expect(api.getCommerceCouponsPage).toHaveBeenCalledWith(42, 2, 25);
    expect(settings.totalCouponCount).toBe(26);
    expect(api.saveCommerceStoreSettings).not.toHaveBeenCalled();
  });

  it('shows a newly created coupon immediately when it fits on the first page', () => {
    const settings = createSettings();
    settings.company = company;
    settings.couponDraft.code = ' welcome10 ';

    settings.saveCoupon();

    expect(settings.coupons.map(entry => entry.coupon.code)).toEqual(['WELCOME10']);
    expect(settings.totalCouponCount).toBe(1);
    expect(settings.couponTotalPages).toBe(1);
    expect(api.getCommerceCouponsPage).not.toHaveBeenCalled();
  });

  it('loads the selected page and uses server-returned pagination metadata', () => {
    const settings = createSettings();
    settings.company = company;
    const coupon: CommerceCoupon = {
      code: 'THIRD',
      discountType: 'percentage',
      discountValue: 10,
      expiresOn: null,
      minimumSubtotal: 0,
      usageLimit: null,
    };
    api.getCommerceCouponsPage.mockReturnValue(of({
      items: [coupon],
      page: 2,
      pageSize: 2,
      totalCount: 5,
      totalPages: 3,
    }));

    settings.onCouponPageChange({ page: 2, pageSize: 2 });

    expect(api.getCommerceCouponsPage).toHaveBeenCalledWith(42, 2, 2);
    expect(settings.coupons.map(entry => entry.coupon.code)).toEqual(['THIRD']);
    expect(settings.totalCouponCount).toBe(5);
    expect(settings.couponTotalPages).toBe(3);
  });

  it('renders coupons in an editable table', () => {
    api.getCommerceCouponsPage.mockReturnValue(of({
      items: [{
        code: 'WELCOME10',
        discountType: 'percentage',
        discountValue: 10,
        expiresOn: null,
        minimumSubtotal: 0,
        usageLimit: null,
      }],
      page: 1,
      pageSize: 25,
      totalCount: 1,
      totalPages: 1,
    }));
    const fixture = TestBed.createComponent(CommerceCouponSettings);

    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.store-config-panel')).toBeNull();
    expect(fixture.nativeElement.querySelector('.coupon-table-panel')).toBeTruthy();
    expect(fixture.nativeElement.querySelector('.coupon-table thead')).toBeTruthy();
    expect(fixture.nativeElement.querySelectorAll('.coupon-table tbody tr')).toHaveLength(1);
    expect(fixture.nativeElement.querySelector('.coupon-table td strong.coupon-code')?.textContent).toContain('WELCOME10');
  });

  it('updates the edited coupon and removes only the selected server coupon', async () => {
    const settings = createSettings();
    settings.company = company;
    const coupon: CommerceCoupon = {
      code: 'NEWCODE',
      discountType: 'fixed',
      discountValue: 5,
      expiresOn: null,
      minimumSubtotal: 0,
      usageLimit: null,
    };
    settings.editingOriginalCode = 'OLDCODE';
    settings.couponDraft = coupon;

    settings.saveCoupon();
    await settings.removeCoupon('NEWCODE');

    expect(api.updateCommerceCoupon).toHaveBeenCalledWith(42, 'OLDCODE', coupon);
    expect(notifications.confirm).toHaveBeenCalled();
    expect(api.deleteCommerceCoupon).toHaveBeenCalledWith(42, 'NEWCODE');
    expect(api.saveCommerceStoreSettings).not.toHaveBeenCalled();
  });
});
