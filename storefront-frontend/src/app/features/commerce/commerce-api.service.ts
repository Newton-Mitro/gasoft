import { HttpHeaders, HttpClient, HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable, throwError } from 'rxjs';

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
  popularity?: number;
  variantOptions?: Array<{ name: string; values: string[] }> | null;
}

export interface DeliveryMethod {
  name: string;
  charge: number;
}

export interface PublicStore {
  storeSlug: string;
  storeName: string;
  logoUrl?: string | null;
  currencyCode: string;
  cashOnDeliveryEnabled: boolean;
  sslCommerzEnabled: boolean;
  stripeEnabled: boolean;
  products: StoreProduct[];
  deliveryMethods?: DeliveryMethod[] | null;
  homeCountryCode?: string | null;
  taxCalculationEnabled?: boolean;
  couponsEnabled?: boolean;
  loyaltyEnabled?: boolean;
  customerAccountsEnabled?: boolean;
  deliveryMethodsEnabled?: boolean;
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

export interface CommerceCheckoutQuote {
  currencyCode: string;
  subtotal: number;
  discountTotal: number;
  shippingTotal: number;
  taxTotal: number;
  grandTotal: number;
  availablePoints?: number;
  pointsRedeemed?: number;
  pointsRedemptionAmount?: number;
  pointsEarned?: number;
  maxRedeemablePoints?: number;
  deliveryMethod: string;
  couponCode: string | null;
  taxComponents: CommerceTaxComponent[];
}

export interface CommerceCheckoutQuoteRequest {
  countryCode: string;
  region: string | null;
  deliveryMethod: string;
  couponCode: string | null;
  lines: CreateCommerceOrder['lines'];
  pointsToRedeem?: number;
}

export interface StoreCustomerLoyaltyBalance {
  availablePoints: number;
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
  grandTotal: number;
  deliveryMethod?: string | null;
  couponCode?: string | null;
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
  expectedGrandTotal?: number;
  pointsToRedeem?: number;
  lines: Array<{ productId: number; quantity: number; variantOptions: Record<string, string> }>;
}

export interface StoreCustomerSession {
  accessToken: string;
  email: string;
  displayName: string;
  phone: string;
  profileImageUrl?: string | null;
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
  discountTotal: number;
  shippingTotal: number;
  deliveryMethod: string;
  couponCode: string | null;
  taxComponents?: CommerceTaxComponent[];
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

@Injectable({ providedIn: 'root' })
export class CommerceApiService {
  constructor(private readonly http: HttpClient) {}

  getPublicStore(slug: string): Observable<PublicStore> {
    return this.http.get<PublicStore>(`/api/v1/public/stores/${encodeURIComponent(slug)}`);
  }

  createPublicOrder(slug: string, order: CreateCommerceOrder): Observable<CommerceOrder> {
    return this.http.post<CommerceOrder>(`/api/v1/public/stores/${encodeURIComponent(slug)}/orders`, order);
  }

  getCheckoutQuote(
    slug: string,
    request: CommerceCheckoutQuoteRequest,
    accessToken?: string,
  ): Observable<CommerceCheckoutQuote> {
    const accountPath = `/api/v1/public/stores/${encodeURIComponent(slug)}/account/quote`;
    if (accessToken) {
      return this.http.post<CommerceCheckoutQuote>(accountPath, request, {
        headers: this.customerAuthorization(accessToken),
      });
    }
    return this.http.post<CommerceCheckoutQuote>(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/quote`,
      request,
    );
  }

  getStoreCustomerLoyalty(
    slug: string,
    accessToken: string,
  ): Observable<StoreCustomerLoyaltyBalance> {
    return this.http.get<StoreCustomerLoyaltyBalance>(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/account/loyalty`,
      { headers: this.customerAuthorization(accessToken) },
    );
  }

  validateCoupon(
    slug: string,
    request: { code: string; subtotal: number; deliveryMethod: string },
  ): Observable<{ isValid: boolean; error: string | null; code: string | null; discountAmount: number }> {
    return this.http.post<{ isValid: boolean; error: string | null; code: string | null; discountAmount: number }>(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/coupons/validate`,
      request,
    );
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

  updateStoreCustomerProfile(
    slug: string,
    request: { phone: string },
    accessToken: string,
  ): Observable<StoreCustomerSession> {
    return this.http.put<StoreCustomerSession>(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/account/profile`,
      request,
      { headers: this.customerAuthorization(accessToken) },
    );
  }

  uploadStoreCustomerProfileImage(
    slug: string,
    image: File,
    accessToken: string,
  ): Observable<{ profileImageUrl: string | null }> {
    const formData = new FormData();
    formData.append('image', image);
    return this.http.post<{ profileImageUrl: string | null }>(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/account/profile/image`,
      formData,
      { headers: this.customerAuthorization(accessToken) },
    );
  }

  getStoreCustomerProfileImage(
    slug: string,
    profileImageUrl: string,
    accessToken: string,
  ): Observable<Blob> {
    const match = /^\/api\/v1\/account\/profile\/image\/(\d+)\/([A-Za-z0-9._-]+)$/.exec(profileImageUrl);
    if (!match) return throwError(() => new Error('The saved profile photo URL is invalid.'));

    return this.http.get(
      `/api/v1/public/stores/${encodeURIComponent(slug)}/account/profile/image/${match[1]}/${encodeURIComponent(match[2])}`,
      { headers: this.customerAuthorization(accessToken), responseType: 'blob' },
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
