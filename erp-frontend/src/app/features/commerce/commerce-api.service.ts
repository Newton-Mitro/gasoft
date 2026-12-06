import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import { PagedResult } from '../../shared/models/paged-result.model';
import { parsePagedResult } from '../../shared/utils/paged-result';

export interface Company {
  id: number;
  code: string;
  legalName: string;
  functionalCurrencyCode: string;
}

export interface Product {
  id: number;
  categoryId: number;
  sku: string;
  name: string;
  description: string | null;
  baseUnitCode: string;
  unitSellingPrice: number | null;
  sellingPriceCurrencyCode: string | null;
  imageUrl: string | null;
}

export interface Party {
  id: number;
  partyNo: string;
  displayName: string;
  isCustomer: boolean;
  isSupplier: boolean;
  email: string | null;
  phone: string | null;
  defaultCurrencyCode: string | null;
}

export interface Invoice {
  id: number;
  partyId: number;
  invoiceNumber: string;
  invoiceDate: string;
  dueDate: string;
  currencyCode: string;
  grandTotal: number;
  status: string;
  customerName?: string | null;
  customerNumber?: string | null;
  lines: Array<{ description: string; quantity: number; grossAmount: number }>;
}

export interface CreateCustomer {
  partyNo?: string | null;
  displayName: string;
  isCustomer: boolean;
  isSupplier: boolean;
  email: string | null;
  phone: string | null;
  defaultCurrencyCode: string | null;
}

export interface CommerceStoreSettings {
  companyId: number;
  companyName: string;
  storeSlug: string;
  currencyCode: string;
  isEnabled: boolean;
  cashOnDeliveryEnabled: boolean;
  sslCommerzEnabled: boolean;
  stripeEnabled: boolean;
  taxCalculationEnabled: boolean;
  couponsEnabled: boolean;
  loyaltyEnabled: boolean;
  customerAccountsEnabled: boolean;
  deliveryMethodsEnabled: boolean;
  deliveryMethods: CommerceDeliveryMethod[];
  coupons: CommerceCoupon[];
}

export interface CommerceDeliveryMethod {
  name: string;
  charge: number;
}

export interface CommerceCoupon {
  code: string;
  discountType: 'percentage' | 'fixed';
  discountValue: number;
  expiresOn: string | null;
  minimumSubtotal: number;
  usageLimit: number | null;
}

export interface StoreProduct {
  id: number;
  categoryId: number;
  categoryName: string;
  sku: string;
  name: string;
  description: string | null;
  unitCode: string;
  unitPrice: number;
  currencyCode: string;
  imageUrl: string | null;
}

export interface PublicStore {
  storeSlug: string;
  storeName: string;
  currencyCode: string;
  cashOnDeliveryEnabled: boolean;
  sslCommerzEnabled: boolean;
  stripeEnabled: boolean;
  products: StoreProduct[];
  taxCalculationEnabled: boolean;
  couponsEnabled: boolean;
  loyaltyEnabled: boolean;
  customerAccountsEnabled: boolean;
  deliveryMethodsEnabled: boolean;
}

export interface CommerceOrderLine {
  productId: number;
  sku: string;
  name: string;
  quantity: number;
  unitPrice: number;
  total: number;
  variantOptions?: Record<string, string> | null;
}

export interface CommerceTaxComponent {
  taxCodeId: number;
  code: string;
  taxType: string;
  ratePercent: number;
  amount: number;
}

export interface CommerceOrder {
  id?: number;
  storeSlug?: string;
  orderNumber: string;
  status: string;
  paymentMethod: string;
  paymentStatus: string;
  customerName?: string;
  customerEmail?: string;
  customerPhone?: string;
  addressLine1?: string;
  addressLine2?: string | null;
  city?: string;
  region?: string | null;
  postalCode?: string | null;
  countryCode?: string;
  currencyCode: string;
  subtotal?: number;
  discountTotal?: number;
  shippingTotal?: number;
  taxTotal?: number;
  taxComponents?: CommerceTaxComponent[];
  deliveryMethod?: string;
  couponCode?: string | null;
  grandTotal: number;
  createdAt?: string;
  fulfilledAt?: string | null;
  salesInvoiceId?: number | null;
  lines: CommerceOrderLine[];
  gatewayUrl?: string | null;
}

export interface CreateCommerceOrder {
  customerName: string;
  email: string;
  phone: string;
  addressLine1: string;
  addressLine2: string | null;
  city: string;
  region: string | null;
  postalCode: string | null;
  countryCode: string;
  paymentMethod: string;
  deliveryMethod: string;
  couponCode: string | null;
  lines: Array<{ productId: number; quantity: number; variantOptions: Record<string, string> }>;
}

export interface StoreCustomerSession {
  accessToken: string;
  email: string;
  displayName: string;
}

export interface StoreCustomerRegistrationResult {
  message: string;
  session: StoreCustomerSession | null;
}

export interface StoreCustomerOrder {
  orderNumber: string;
  status: string;
  paymentMethod: string;
  paymentStatus: string;
  currencyCode: string;
  grandTotal: number;
  createdAt: string;
  lines: CommerceOrderLine[];
}

@Injectable({ providedIn: 'root' })
export class CommerceApiService {
  constructor(private readonly http: HttpClient) {}

  getCompanies(): Observable<Company[]> {
    return this.http.get<Company[]>('/api/v1/tenant/companies');
  }

  getCompany(companyId: number): Observable<Company> {
    return this.http.get<Company>(`/api/v1/companies/${companyId}`);
  }

  getProducts(companyId: number): Observable<Product[]> {
    return this.http.get<Product[]>(`/api/v1/companies/${companyId}/items`);
  }

  getCustomers(): Observable<Party[]> {
    return this.http.get<Party[]>('/api/v1/parties/');
  }

  createCustomer(customer: CreateCustomer): Observable<Party> {
    return this.http.post<Party>('/api/v1/parties/', customer);
  }

  getInvoices(companyId: number): Observable<Invoice[]> {
    return this.http.get<Invoice[]>(`/api/v1/companies/${companyId}/sales-invoices`);
  }

  getInvoicesPage(companyId: number, page: number, pageSize: number): Observable<PagedResult<Invoice>> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);
    return this.http.get<unknown>(`/api/v1/companies/${companyId}/sales-invoices/page`, { params })
      .pipe(map(result => parsePagedResult(result, isInvoice, 'sales invoices')));
  }

  getCommerceStoreSettings(companyId: number): Observable<CommerceStoreSettings> {
    return this.http.get<CommerceStoreSettings>(`/api/v1/companies/${companyId}/commerce/store`);
  }

  getCommerceCouponsPage(companyId: number, page: number, pageSize: number): Observable<PagedResult<CommerceCoupon>> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);
    return this.http.get<unknown>(`/api/v1/companies/${companyId}/commerce/coupons/page`, { params })
      .pipe(map(result => parsePagedResult(result, isCommerceCoupon, 'commerce coupons')));
  }

  createCommerceCoupon(companyId: number, coupon: CommerceCoupon): Observable<CommerceCoupon> {
    return this.http.post<CommerceCoupon>(`/api/v1/companies/${companyId}/commerce/coupons`, coupon);
  }

  updateCommerceCoupon(companyId: number, code: string, coupon: CommerceCoupon): Observable<CommerceCoupon> {
    return this.http.put<CommerceCoupon>(
      `/api/v1/companies/${companyId}/commerce/coupons/${encodeURIComponent(code)}`,
      coupon,
    );
  }

  deleteCommerceCoupon(companyId: number, code: string): Observable<void> {
    return this.http.delete<void>(
      `/api/v1/companies/${companyId}/commerce/coupons/${encodeURIComponent(code)}`,
    );
  }

  saveCommerceStoreSettings(
    companyId: number,
    settings: Pick<
      CommerceStoreSettings,
      'storeSlug' | 'isEnabled' | 'cashOnDeliveryEnabled' | 'sslCommerzEnabled' | 'stripeEnabled'
      | 'deliveryMethods' | 'coupons' | 'taxCalculationEnabled' | 'couponsEnabled' | 'loyaltyEnabled'
      | 'customerAccountsEnabled' | 'deliveryMethodsEnabled'
    >,
  ): Observable<CommerceStoreSettings> {
    return this.http.put<CommerceStoreSettings>(`/api/v1/companies/${companyId}/commerce/store`, settings);
  }

  getCommerceOrders(companyId: number): Observable<CommerceOrder[]> {
    return this.http.get<CommerceOrder[]>(`/api/v1/companies/${companyId}/commerce/orders`);
  }

  getCommerceOrdersPage(companyId: number, page: number, pageSize: number): Observable<PagedResult<CommerceOrder>> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);
    return this.http.get<unknown>(`/api/v1/companies/${companyId}/commerce/orders/page`, { params })
      .pipe(map(result => parsePagedResult(result, isCommerceOrder, 'commerce orders')));
  }

  fulfillCommerceOrder(companyId: number, orderId: number, paymentReceived: boolean): Observable<CommerceOrder> {
    return this.http.post<CommerceOrder>(
      `/api/v1/companies/${companyId}/commerce/orders/${orderId}/fulfill`,
      { paymentReceived },
    );
  }

  updateCommerceOrderStatus(
    companyId: number,
    orderId: number,
    status: string,
    paymentReceived = false,
  ): Observable<CommerceOrder> {
    return this.http.post<CommerceOrder>(
      `/api/v1/companies/${companyId}/commerce/orders/${orderId}/status`,
      { status, paymentReceived },
    );
  }

  getPublicStore(slug: string): Observable<PublicStore> {
    return this.http.get<PublicStore>(`/api/v1/public/stores/${encodeURIComponent(slug)}`);
  }

  createPublicOrder(slug: string, order: CreateCommerceOrder): Observable<CommerceOrder> {
    return this.http.post<CommerceOrder>(`/api/v1/public/stores/${encodeURIComponent(slug)}/orders`, order);
  }

  getPublicOrder(slug: string, orderNumber: string): Observable<CommerceOrder> {
    return this.http.get<CommerceOrder>(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/orders/${encodeURIComponent(orderNumber)}`,
    );
  }

  registerStoreCustomer(
    slug: string,
    request: { displayName: string; email: string; password: string },
  ): Observable<StoreCustomerRegistrationResult> {
    return this.http.post<StoreCustomerRegistrationResult>(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/account/register`,
      request,
    );
  }

  loginStoreCustomer(
    slug: string,
    request: { email: string; password: string },
  ): Observable<StoreCustomerSession> {
    return this.http.post<StoreCustomerSession>(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/account/login`,
      request,
    );
  }

  verifyStoreCustomerEmail(
    slug: string,
    request: { email: string; token: string },
  ): Observable<StoreCustomerSession> {
    return this.http.post<StoreCustomerSession>(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/account/verify-email`,
      request,
    );
  }

  requestStoreCustomerPasswordReset(slug: string, email: string): Observable<{ message: string }> {
    return this.http.post<{ message: string }>(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/account/password/forgot`,
      { email },
    );
  }

  resetStoreCustomerPassword(
    slug: string,
    request: { email: string; token: string; newPassword: string },
  ): Observable<void> {
    return this.http.post<void>(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/account/password/reset`,
      request,
    );
  }

  getStoreCustomerOrders(
    slug: string,
    accessToken: string,
    page: number,
    pageSize: number,
  ): Observable<PagedResult<StoreCustomerOrder>> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);
    return this.http.get<PagedResult<StoreCustomerOrder>>(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/account/orders`,
      { headers: this.customerAuthorization(accessToken), params },
    );
  }

  createStoreCustomerOrder(
    slug: string,
    order: CreateCommerceOrder,
    accessToken: string,
  ): Observable<CommerceOrder> {
    return this.http.post<CommerceOrder>(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/account/orders`,
      order,
      { headers: this.customerAuthorization(accessToken) },
    );
  }

  private customerAuthorization(accessToken: string): HttpHeaders {
    return new HttpHeaders({ Authorization: `Bearer ${accessToken}` });
  }
}

function isCommerceOrder(value: unknown): value is CommerceOrder {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
  const order = value as Record<string, unknown>;
  return Number.isSafeInteger(order['id']) &&
    typeof order['orderNumber'] === 'string' &&
    typeof order['status'] === 'string' &&
    typeof order['paymentMethod'] === 'string' &&
    typeof order['paymentStatus'] === 'string' &&
    typeof order['currencyCode'] === 'string' &&
    isFiniteNumber(order['grandTotal']) &&
    typeof order['createdAt'] === 'string' &&
    Array.isArray(order['lines']) &&
    order['lines'].every(isCommerceOrderLine);
}

function isCommerceCoupon(value: unknown): value is CommerceCoupon {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
  const coupon = value as Record<string, unknown>;
  return typeof coupon['code'] === 'string' &&
    (coupon['discountType'] === 'percentage' || coupon['discountType'] === 'fixed') &&
    isFiniteNumber(coupon['discountValue']) &&
    (coupon['expiresOn'] === null || typeof coupon['expiresOn'] === 'string') &&
    isFiniteNumber(coupon['minimumSubtotal']) &&
    (coupon['usageLimit'] === null || Number.isSafeInteger(coupon['usageLimit']));
}

function isInvoice(value: unknown): value is Invoice {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
  const invoice = value as Record<string, unknown>;
  return Number.isSafeInteger(invoice['id']) &&
    Number.isSafeInteger(invoice['partyId']) &&
    typeof invoice['invoiceNumber'] === 'string' &&
    typeof invoice['invoiceDate'] === 'string' &&
    typeof invoice['dueDate'] === 'string' &&
    typeof invoice['currencyCode'] === 'string' &&
    isFiniteNumber(invoice['grandTotal']) &&
    typeof invoice['status'] === 'string' &&
    Array.isArray(invoice['lines']) &&
    (invoice['customerName'] === undefined || invoice['customerName'] === null || typeof invoice['customerName'] === 'string') &&
    (invoice['customerNumber'] === undefined || invoice['customerNumber'] === null || typeof invoice['customerNumber'] === 'string');
}

function isCommerceOrderLine(value: unknown): boolean {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
  const line = value as Record<string, unknown>;
  return Number.isSafeInteger(line['productId']) &&
    typeof line['sku'] === 'string' &&
    typeof line['name'] === 'string' &&
    isFiniteNumber(line['quantity']) &&
    isFiniteNumber(line['unitPrice']) &&
    isFiniteNumber(line['total']);
}

function isFiniteNumber(value: unknown): value is number {
  return typeof value === 'number' && Number.isFinite(value);
}
