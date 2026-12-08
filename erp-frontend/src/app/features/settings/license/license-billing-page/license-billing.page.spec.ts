import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { of, Subject } from 'rxjs';
import { vi } from 'vitest';
import { AuthService } from '../../../../core/auth.service';
import { TenantLicensePlan, TenantLicenseService } from '../tenant-license.service';
import { LicenseBillingPageComponent } from './license-billing.page';

describe('LicenseBillingPageComponent', () => {
  const plans: TenantLicensePlan[] = [
    {
      code: 'STARTER',
      name: 'Starter',
      maxCompanies: 3,
      maxActiveMembers: 5,
      billingTerm: 'MonthlyOrAnnual',
      trialDays: null,
      isAvailable: true,
      monthlyPriceMinorUnits: 10000,
      annualPriceMinorUnits: 100000,
      priceCurrencyCode: 'BDT',
    },
  ];
  const licenses = {
    getSummary: vi.fn(() => of({
      planCode: 'FREE',
      planName: 'Free',
      status: 'Active',
      startsAt: '2026-01-01T00:00:00Z',
      expiresAt: null,
      graceEndsAt: null,
      companyUsage: 1,
      companyLimit: 1,
      activeMemberUsage: 1,
      activeMemberLimit: 2,
      isOverQuota: false,
      monthlyPriceMinorUnits: null,
      annualPriceMinorUnits: null,
      priceCurrencyCode: null,
      daysUntilExpiry: null,
    })),
    getPlans: vi.fn(() => of(plans)),
    startPurchase: vi.fn(),
    getPaymentStatus: vi.fn(),
  };
  let fixture: ComponentFixture<LicenseBillingPageComponent>;

  beforeEach(() => {
    licenses.getPlans.mockReturnValue(of(plans));
    TestBed.configureTestingModule({
      imports: [LicenseBillingPageComponent],
      providers: [
        { provide: ActivatedRoute, useValue: { queryParamMap: of(convertToParamMap({})) } },
        { provide: AuthService, useValue: { getProfile: vi.fn(() => of({ displayName: 'Owner', email: 'owner@example.com' })) } },
        { provide: TenantLicenseService, useValue: licenses },
      ],
    });
    fixture = TestBed.createComponent(LicenseBillingPageComponent);
    fixture.detectChanges();
  });

  it('shows configured prices and updates the amount when the billing term changes', async () => {
    await fixture.whenStable();
    fixture.detectChanges();

    const page = fixture.componentInstance;
    expect(page.selectedPrice).toBe(10000);
    expect(fixture.nativeElement.textContent).toContain('Monthly');
    expect(fixture.nativeElement.textContent).toContain('BDT');

    const trigger = fixture.nativeElement.querySelector('.term-field .searchable-select-trigger') as HTMLButtonElement;
    expect(trigger.textContent).toContain('Monthly');
    trigger.click();

    const search = document.body.querySelector('.searchable-select-search') as HTMLInputElement;
    search.value = 'Annual';
    search.dispatchEvent(new Event('input', { bubbles: true }));
    const annualOption = document.body.querySelector('.searchable-select-option') as HTMLButtonElement;
    expect(annualOption.textContent).toBe('Annual');
    annualOption.click();
    fixture.detectChanges();

    expect(page.selectedPrice).toBe(100000);
    expect(fixture.nativeElement.textContent).toContain('BDT');
  });

  it('shows all configured plans and offers checkout only for paid self-service plans', async () => {
    fixture.destroy();
    const allPlans = [
      { ...plans[0], code: 'BUSINESS', name: 'Business', maxCompanies: 10, maxActiveMembers: 25, monthlyPriceMinorUnits: null, annualPriceMinorUnits: null, priceCurrencyCode: null },
      { ...plans[0], code: 'ENTERPRISE', name: 'Enterprise', maxCompanies: null, maxActiveMembers: null, billingTerm: 'Contract', monthlyPriceMinorUnits: null, annualPriceMinorUnits: null, priceCurrencyCode: null },
      { ...plans[0], code: 'FREE', name: 'Free', maxCompanies: 1, maxActiveMembers: 2, billingTerm: 'Perpetual', monthlyPriceMinorUnits: null, annualPriceMinorUnits: null, priceCurrencyCode: null },
      { ...plans[0], code: 'LEGACY', name: 'Legacy', maxCompanies: null, maxActiveMembers: null, billingTerm: 'Perpetual', monthlyPriceMinorUnits: null, annualPriceMinorUnits: null, priceCurrencyCode: null },
      plans[0],
      { ...plans[0], code: 'TRIAL', name: 'Trial', maxCompanies: 2, maxActiveMembers: 2, billingTerm: 'Trial', trialDays: 14, monthlyPriceMinorUnits: null, annualPriceMinorUnits: null, priceCurrencyCode: null },
    ];
    licenses.getPlans.mockReturnValue(of(allPlans));
    fixture = TestBed.createComponent(LicenseBillingPageComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    const codeElements = fixture.nativeElement.querySelectorAll('.plan-card .plan-code') as NodeListOf<HTMLElement>;
    const codes = Array.from(codeElements, element => element.textContent?.trim());
    expect(codes).toEqual(['BUSINESS', 'ENTERPRISE', 'FREE', 'LEGACY', 'STARTER', 'TRIAL']);
    expect(fixture.nativeElement.querySelectorAll('.plan-select-button')).toHaveLength(2);
    expect(fixture.componentInstance.selectedPlanCode).toBe('STARTER');
    expect(fixture.nativeElement.textContent).toContain('Contact your platform administrator to discuss a contract.');
    expect(fixture.nativeElement.textContent).toContain('Existing workspaces only');
  });

  it('updates the loading view when plans arrive asynchronously', async () => {
    fixture.destroy();
    const planResponse = new Subject<typeof plans>();
    licenses.getPlans.mockReturnValue(planResponse.asObservable());
    fixture = TestBed.createComponent(LicenseBillingPageComponent);
    fixture.autoDetectChanges();

    planResponse.next(plans);
    await fixture.whenStable();

    expect(fixture.nativeElement.textContent).not.toContain('Loading plans');
    expect(fixture.nativeElement.textContent).toContain('Starter');
    expect(fixture.nativeElement.querySelector('app-input input#customer-name')).not.toBeNull();
  });

  it('shows a retry state instead of claiming no plans exist when loading fails', async () => {
    fixture.destroy();
    const failedResponse = new Subject<typeof plans>();
    const retryResponse = new Subject<typeof plans>();
    licenses.getPlans
      .mockReturnValueOnce(failedResponse.asObservable())
      .mockReturnValueOnce(retryResponse.asObservable());
    fixture = TestBed.createComponent(LicenseBillingPageComponent);
    fixture.autoDetectChanges();

    failedResponse.error(new Error('Temporary API failure'));
    await fixture.whenStable();

    expect(fixture.nativeElement.textContent).toContain('Plans couldn’t be loaded');
    expect(fixture.nativeElement.textContent).not.toContain('No license plans are available');

    fixture.nativeElement.querySelector('.plan-message button').click();
    expect(fixture.componentInstance.loading).toBe(true);

    retryResponse.next(plans);
    await fixture.whenStable();
    expect(fixture.nativeElement.textContent).toContain('Starter');
  });
});
