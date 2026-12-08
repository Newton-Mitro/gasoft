import { Injectable } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../../core/api.service';

const ENDPOINT = '/api/v1/tenant/license';

export interface TenantLicenseSummary {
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

export interface TenantLicensePlan {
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

export interface TenantLicensePurchaseRequest {
  planCode: string;
  term: 'Monthly' | 'Annual';
  customerName: string;
  customer: {
    email: string;
    phone: string;
    addressLine1: string;
    city: string;
    postalCode: string;
    country: string;
  };
}

export interface TenantLicensePayment {
  transactionId: string;
  planCode: string;
  billingTerm: string;
  amount: number;
  currencyCode: string;
  status: string;
}

@Injectable({ providedIn: 'root' })
export class TenantLicenseService {
  constructor(private readonly api: ApiService) {}

  getSummary(): Observable<TenantLicenseSummary> {
    return this.api.get<unknown>(ENDPOINT, false).pipe(
      map(parseTenantLicenseSummary),
    );
  }

  getPlans(): Observable<TenantLicensePlan[]> {
    return this.api.get<TenantLicensePlan[]>(`${ENDPOINT}/plans`, false);
  }

  startPurchase(request: TenantLicensePurchaseRequest): Observable<{ transactionId: string; gatewayUrl: string }> {
    return this.api.post<{ transactionId: string; gatewayUrl: string }>(
      `${ENDPOINT}/payments/sslcommerz`,
      request,
      false,
    );
  }

  getPaymentStatus(transactionId: string): Observable<TenantLicensePayment> {
    return this.api.get<TenantLicensePayment>(
      `${ENDPOINT}/payments/${encodeURIComponent(transactionId)}`,
      false,
    );
  }
}

function parseTenantLicenseSummary(value: unknown): TenantLicenseSummary {
  if (!value || typeof value !== 'object') {
    throw new Error('The workspace license response has an unsupported format.');
  }
  const row = value as Record<string, unknown>;
  if (
    typeof row['planCode'] !== 'string' ||
    typeof row['planName'] !== 'string' ||
    typeof row['status'] !== 'string' ||
    typeof row['startsAt'] !== 'string' ||
    !isNullableString(row['expiresAt']) ||
    !isNullableString(row['graceEndsAt']) ||
    !isCount(row['companyUsage']) ||
    !isNullableCount(row['companyLimit']) ||
    !isCount(row['activeMemberUsage']) ||
    !isNullableCount(row['activeMemberLimit']) ||
    typeof row['isOverQuota'] !== 'boolean' ||
    !isNullableCount(row['monthlyPriceMinorUnits']) ||
    !isNullableCount(row['annualPriceMinorUnits']) ||
    !isNullableString(row['priceCurrencyCode']) ||
    !isNullableInteger(row['daysUntilExpiry'])
  ) {
    throw new Error('The workspace license response contains invalid data.');
  }

  return value as TenantLicenseSummary;
}

function isCount(value: unknown): value is number {
  return typeof value === 'number' && Number.isSafeInteger(value) && value >= 0;
}

function isNullableCount(value: unknown): value is number | null {
  return value === null || isCount(value);
}

function isNullableInteger(value: unknown): value is number | null {
  return value === null || (typeof value === 'number' && Number.isSafeInteger(value));
}

function isNullableString(value: unknown): value is string | null {
  return value === null || typeof value === 'string';
}
