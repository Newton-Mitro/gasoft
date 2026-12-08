import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  AssignLicenseRequest,
  LicenseAdminService,
  LicensePlan,
  PagedResult,
  PlatformTenantLicense,
  UpdatePlanRequest,
  UpdatePricingRequest,
} from '../../core/license-admin.service';
import { AdminDashboardComponent } from './admin-dashboard.component';

describe('AdminDashboardComponent', () => {
  let fixture: ComponentFixture<AdminDashboardComponent>;
  let service: Pick<LicenseAdminService, 'getTenants' | 'getTenantsPage' | 'getPlans' | 'assignLicense' | 'updatePricing' | 'updatePlan'>;
  const tenant: PlatformTenantLicense = {
    tenantId: 7,
    tenantName: 'Northwind',
    tenantSlug: 'northwind',
    license: {
      planCode: 'LEGACY',
      planName: 'Legacy',
      status: 'Active',
      startsAt: '2026-01-01T00:00:00Z',
      expiresAt: null,
      graceEndsAt: null,
      companyUsage: 2,
      companyLimit: 2,
      activeMemberUsage: 3,
      activeMemberLimit: 3,
      isOverQuota: false,
      monthlyPriceMinorUnits: null,
      annualPriceMinorUnits: null,
      priceCurrencyCode: null,
      daysUntilExpiry: null,
    },
  };
  const plan: LicensePlan = {
    code: 'STARTER',
    name: 'Starter',
    maxCompanies: 3,
    maxActiveMembers: 5,
    billingTerm: 'MonthlyOrAnnual',
    trialDays: null,
    isAvailable: true,
    monthlyPriceMinorUnits: null,
    annualPriceMinorUnits: null,
    priceCurrencyCode: null,
  };

  beforeEach(() => {
    service = {
      getTenants: vi.fn(() => of([tenant])),
      getTenantsPage: vi.fn((page, pageSize) => of({
        items: [tenant],
        page,
        pageSize,
        totalCount: 41,
        totalPages: 3,
      } satisfies PagedResult<PlatformTenantLicense>)),
      getPlans: vi.fn(() => of([plan])),
      assignLicense: vi.fn((_tenantId: number, _request: AssignLicenseRequest) => of(tenant)),
      updatePricing: vi.fn((_planCode: string, _request: UpdatePricingRequest) => of(plan)),
      updatePlan: vi.fn((_planCode: string, _request: UpdatePlanRequest) => of({ ...plan, name: 'Starter Plus', maxCompanies: 5 })),
    };
    TestBed.configureTestingModule({
      imports: [AdminDashboardComponent],
      providers: [provideRouter([]), { provide: LicenseAdminService, useValue: service }],
    });
    fixture = TestBed.createComponent(AdminDashboardComponent);
    fixture.detectChanges();
  });

  it('renders overview metrics separately from workspace details', () => {
    const text = fixture.nativeElement.textContent as string;
    expect(text).toContain('Total workspaces');
    expect(text).toContain('On trial');
    expect(text).toContain('Workspaces by plan');
    expect(text).toContain('License status');
    expect(text).not.toContain('Northwind');
  });

  it('calculates chart shares from current workspace licenses', () => {
    const secondTenant: PlatformTenantLicense = {
      ...tenant,
      tenantId: 8,
      tenantName: 'Contoso',
      license: {
        ...tenant.license,
        planCode: 'STARTER',
        planName: 'Starter',
        status: 'PastDue',
      },
    };
    fixture.componentInstance.tenants.set([tenant, secondTenant]);

    expect(fixture.componentInstance.planDistribution).toEqual([
      { label: 'Legacy', count: 1, percentage: 50 },
      { label: 'Starter', count: 1, percentage: 50 },
    ]);
    expect(fixture.componentInstance.statusDistribution).toEqual([
      { label: 'Active', count: 1, percentage: 50 },
      { label: 'PastDue', count: 1, percentage: 50 },
    ]);
  });

  it('renders workspace usage on the workspaces page', () => {
    vi.mocked(service.getTenantsPage).mockClear();
    fixture.componentRef.setInput('page', 'workspaces');
    fixture.detectChanges();
    const text = fixture.nativeElement.textContent as string;
    expect(service.getTenantsPage).toHaveBeenCalledWith(1, 25, '');
    expect(text).toContain('Northwind');
    expect(text).toContain('2 / 2');
    expect(text).toContain('3 / 3');
    expect(text).toContain('Legacy');
    expect(text).toContain('Showing 1–25 of 41');
    expect(text).toContain('Page 1 of 3');
  });

  it('requests the selected page and resets paging when page size changes', () => {
    fixture.componentRef.setInput('page', 'workspaces');
    fixture.detectChanges();
    vi.mocked(service.getTenantsPage).mockClear();

    fixture.componentInstance.goToWorkspacePage(2);
    expect(service.getTenantsPage).toHaveBeenLastCalledWith(2, 25, '');

    fixture.componentInstance.onWorkspacePageSizeChanged('10');
    expect(service.getTenantsPage).toHaveBeenLastCalledWith(1, 10, '');
  });

  it('renders the plan catalog on its own page', () => {
    fixture.componentRef.setInput('page', 'plans');
    fixture.detectChanges();
    const text = fixture.nativeElement.textContent as string;
    expect(text).toContain('Plan catalog');
    expect(text).toContain('Starter');
    expect(text).toContain('Configure pricing');
    expect(text).not.toContain('Northwind');
  });

  it('updates plan name and limits from the plan editor', () => {
    fixture.componentRef.setInput('page', 'plans');
    fixture.detectChanges();
    const buttons = fixture.nativeElement.querySelectorAll('button') as NodeListOf<HTMLButtonElement>;
    const editButton = Array.from(buttons)
      .find(button => button.textContent?.trim() === 'Edit plan');
    expect(editButton).toBeDefined();
    editButton?.click();
    fixture.detectChanges();

    const component = fixture.componentInstance;
    expect(fixture.nativeElement.textContent).toContain('Edit Starter');
    component.planForm.name = 'Starter Plus';
    component.planForm.maxCompanies = 5;
    component.planForm.maxActiveMembers = 10;
    component.savePlan();

    expect(service.updatePlan).toHaveBeenCalledWith('STARTER', {
      name: 'Starter Plus',
      maxCompanies: 5,
      maxActiveMembers: 10,
      trialDays: null,
      isAvailable: true,
    });
    expect(component.editingPlan()).toBeNull();
    expect(component.plans()[0].name).toBe('Starter Plus');
    expect(component.notice()).toContain('Starter Plus plan updated');
  });

  it('submits the selected paid term and custom limit override', () => {
    const component = fixture.componentInstance;
    component.openAssignment(tenant);
    component.onPlanChange('STARTER');
    component.assignment.term = 'Annual';
    component.assignment.companyLimitOverride = 4;
    component.saveAssignment();

    expect(service.assignLicense).toHaveBeenCalledWith(7, {
      planCode: 'STARTER',
      term: 'Annual',
      expiresAt: null,
      companyLimitOverride: 4,
      activeMemberLimitOverride: null,
      suspended: false,
    });
    expect(component.selectedTenant()).toBeNull();
  });
});
