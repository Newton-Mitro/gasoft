import { HttpClient } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export interface Company {
  id: number;
  code: string;
  legalName: string;
  functionalCurrencyCode: string;
}

export interface Category {
  id: number;
  code: string;
  name: string;
}

export interface UnitOfMeasure {
  code: string;
  name: string;
  decimalPlaces: number;
}

export interface Product {
  id: number;
  categoryId: number;
  sku: string;
  name: string;
  baseUnitCode: string;
  costingMethod: string;
  unitSellingPrice: number | null;
  sellingPriceCurrencyCode: string | null;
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
  lines: Array<{ description: string; quantity: number; grossAmount: number }>;
}

export interface CreateProduct {
  categoryId: number;
  sku: string;
  name: string;
  baseUnitCode: string;
  costingMethod: 'FIFO' | 'AVCO';
  unitSellingPrice: number | null;
}

export interface CreateCustomer {
  partyNo: string;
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
}

export interface StoreProduct {
  id: number;
  sku: string;
  name: string;
  unitCode: string;
  unitPrice: number;
  currencyCode: string;
}

export interface PublicStore {
  storeSlug: string;
  storeName: string;
  currencyCode: string;
  cashOnDeliveryEnabled: boolean;
  sslCommerzEnabled: boolean;
  products: StoreProduct[];
}

export interface CommerceOrderLine {
  productId: number;
  sku: string;
  name: string;
  quantity: number;
  unitPrice: number;
  total: number;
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
  taxTotal?: number;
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
  lines: Array<{ productId: number; quantity: number }>;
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

  getCategories(): Observable<Category[]> {
    return this.http.get<Category[]>('/api/v1/item-categories');
  }

  getUnits(): Observable<UnitOfMeasure[]> {
    return this.http.get<UnitOfMeasure[]>('/api/v1/units-of-measure');
  }

  getProducts(companyId: number): Observable<Product[]> {
    return this.http.get<Product[]>(`/api/v1/companies/${companyId}/items`);
  }

  createProduct(companyId: number, product: CreateProduct): Observable<Product> {
    return this.http.post<Product>(`/api/v1/companies/${companyId}/items`, product);
  }

  updateProduct(companyId: number, productId: number, product: CreateProduct): Observable<Product> {
    return this.http.put<Product>(`/api/v1/companies/${companyId}/items/${productId}`, product);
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

  getCommerceStoreSettings(companyId: number): Observable<CommerceStoreSettings> {
    return this.http.get<CommerceStoreSettings>(`/api/v1/companies/${companyId}/commerce/store`);
  }

  saveCommerceStoreSettings(
    companyId: number,
    settings: Pick<CommerceStoreSettings, 'storeSlug' | 'isEnabled' | 'cashOnDeliveryEnabled' | 'sslCommerzEnabled'>,
  ): Observable<CommerceStoreSettings> {
    return this.http.put<CommerceStoreSettings>(`/api/v1/companies/${companyId}/commerce/store`, settings);
  }

  getCommerceOrders(companyId: number): Observable<CommerceOrder[]> {
    return this.http.get<CommerceOrder[]>(`/api/v1/companies/${companyId}/commerce/orders`);
  }

  fulfillCommerceOrder(companyId: number, orderId: number, paymentReceived: boolean): Observable<CommerceOrder> {
    return this.http.post<CommerceOrder>(
      `/api/v1/companies/${companyId}/commerce/orders/${orderId}/fulfill`,
      { paymentReceived },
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
}
