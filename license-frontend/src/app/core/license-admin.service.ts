import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export interface LicenseSummary {
  planCode: string;
  planName: string;
  status: string;
  startsAt: string;
  expiresAt: string | null;
  graceEndsAt: string | null;
  companyUsage: number;
  companyLimit: number | null;
  activeMemberUsage: number;
  activeMemberLimit: number | null;
  isOverQuota: boolean;
  monthlyPriceMinorUnits: number | null;
  annualPriceMinorUnits: number | null;
  priceCurrencyCode: string | null;
  daysUntilExpiry: number | null;
}

export interface PlatformTenantLicense {
  tenantId: number;
  tenantName: string;
  tenantSlug: string;
  license: LicenseSummary;
}

export interface PlatformLicensePayment {
  id: number;
  tenantId: number;
  tenantName: string;
  tenantSlug: string;
  userId: number;
  transactionId: string;
  planCode: string;
  planName: string;
  billingTerm: string;
  amount: number;
  currencyCode: string;
  status: string;
  gatewayTransactionId: string | null;
  validationId: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface LicensePlan {
  code: string;
  name: string;
  maxCompanies: number | null;
  maxActiveMembers: number | null;
  billingTerm: string;
  trialDays: number | null;
  isAvailable: boolean;
  monthlyPriceMinorUnits: number | null;
  annualPriceMinorUnits: number | null;
  priceCurrencyCode: string | null;
}

export interface AssignLicenseRequest {
  planCode: string;
  term: string | null;
  expiresAt: string | null;
  companyLimitOverride: number | null;
  activeMemberLimitOverride: number | null;
  suspended: boolean;
}

export interface UpdatePricingRequest {
  monthlyPriceMinorUnits: number | null;
  annualPriceMinorUnits: number | null;
  priceCurrencyCode: string | null;
}

export interface UpdatePlanRequest {
  name: string;
  maxCompanies: number | null;
  maxActiveMembers: number | null;
  trialDays: number | null;
  isAvailable: boolean;
}

@Injectable({ providedIn: 'root' })
export class LicenseAdminService {
  private readonly baseUrl = '/api/v1/platform/licenses';

  constructor(private readonly http: HttpClient) {}

  getPlans(): Observable<LicensePlan[]> {
    return this.http.get<LicensePlan[]>(`${this.baseUrl}/plans`);
  }

  getTenants(): Observable<PlatformTenantLicense[]> {
    return this.http.get<PlatformTenantLicense[]>(`${this.baseUrl}/tenants`);
  }

  getTenantsPage(page: number, pageSize: number, search: string): Observable<PagedResult<PlatformTenantLicense>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (search.trim()) params = params.set('search', search.trim());
    return this.http.get<PagedResult<PlatformTenantLicense>>(`${this.baseUrl}/tenants/page`, { params });
  }

  getPaymentsPage(
    page: number,
    pageSize: number,
    search: string,
    status: string,
  ): Observable<PagedResult<PlatformLicensePayment>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (search.trim()) params = params.set('search', search.trim());
    if (status) params = params.set('status', status);
    return this.http.get<PagedResult<PlatformLicensePayment>>(`${this.baseUrl}/payments/page`, { params });
  }

  assignLicense(tenantId: number, request: AssignLicenseRequest): Observable<PlatformTenantLicense> {
    return this.http.put<PlatformTenantLicense>(`${this.baseUrl}/tenants/${tenantId}`, request);
  }

  updatePricing(planCode: string, request: UpdatePricingRequest): Observable<LicensePlan> {
    return this.http.put<LicensePlan>(`${this.baseUrl}/plans/${encodeURIComponent(planCode)}/pricing`, request);
  }

  updatePlan(planCode: string, request: UpdatePlanRequest): Observable<LicensePlan> {
    return this.http.put<LicensePlan>(`${this.baseUrl}/plans/${encodeURIComponent(planCode)}`, request);
  }
}
