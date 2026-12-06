import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import {
  Observable,
  TimeoutError,
  catchError,
  forkJoin,
  map,
  throwError,
  throwIfEmpty,
  timeout,
} from 'rxjs';

const REGISTER_DATA_TIMEOUT_MS = 30_000;

export interface PosItem {
  id: number;
  categoryId: number;
  sku: string;
  name: string;
  description: string | null;
  baseUnitCode: string;
  unitSellingPrice: number | null;
  sellingPriceCurrencyCode: string | null;
  imageUrl: string | null;
  variantOptions?: Array<{ name: string; values: string[] }> | null;
}

export interface PosCategory {
  id: number;
  code: string;
  name: string;
}

export interface PosBalance {
  itemId: number | string;
  warehouseId: number | string;
  quantity: number | string;
}

export interface PosCustomer {
  id: number;
  partyNo: string;
  displayName: string;
  isCustomer: boolean;
  isSupplier?: boolean;
  email?: string | null;
  phone?: string | null;
  defaultCurrencyCode?: string | null;
  loyaltyPoints?: number;
}

export interface PosPage<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface PosStoreOrderLine {
  productId: number;
  sku: string;
  name: string;
  quantity: number;
  unitPrice: number;
  total: number;
  variantOptions?: Record<string, string> | null;
}

export interface PosStoreOrder {
  id: number;
  orderNumber: string;
  status: string;
  paymentMethod: string;
  paymentStatus: string;
  customerName: string;
  customerEmail: string;
  customerPhone: string;
  addressLine1: string;
  addressLine2: string | null;
  city: string;
  region: string | null;
  postalCode: string | null;
  countryCode: string;
  currencyCode: string;
  subtotal: number;
  discountTotal: number;
  shippingTotal: number;
  taxTotal: number;
  grandTotal: number;
  createdAt: string;
  fulfilledAt: string | null;
  salesInvoiceId: number | null;
  lines: PosStoreOrderLine[];
  deliveryMethod: string;
  couponCode: string | null;
}

export interface PosSalesInvoice {
  id: number;
  partyId: number;
  invoiceNumber: string;
  invoiceDate: string;
  dueDate: string;
  currencyCode: string;
  grandTotal: number;
  allocatedTotal: number;
  creditedTotal: number;
  refundedTotal: number;
  status: string;
  customerName?: string | null;
  customerNumber?: string | null;
}

export interface PosSalesInvoiceLine {
  id: number;
  description: string;
  quantity: number;
  unitPrice: number;
  netAmount: number;
  taxRatePercent: number;
  taxAmount: number;
  grossAmount: number;
}

export interface PosSalesInvoiceDetails extends PosSalesInvoice {
  companyId: number;
  journalEntryId: number | null;
  exchangeRate: number;
  netTotal: number;
  taxTotal: number;
  lines: PosSalesInvoiceLine[];
}

export interface CreatePosCustomerInput {
  partyNo: null;
  displayName: string;
  email: string | null;
  phone: string | null;
}

export interface UpdatePosCustomerInput {
  partyNo: string;
  displayName: string;
  isCustomer: boolean;
  isSupplier: boolean;
  email: string | null;
  phone: string | null;
  defaultCurrencyCode: string | null;
}

export interface PosCompany {
  id: number;
  legalName: string;
  functionalCurrencyCode: string;
  cityRegion?: string | null;
  country?: string | null;
}

export interface PosSettings {
  warehouseId: number | null;
  journalId: number | null;
  accountingPeriodId: number | null;
  revenueAccountId: number | null;
  shippingRevenueAccountId: number | null;
  receivableAccountId: number | null;
  settlementAccountId: number | null;
  cardSettlementAccountId: number | null;
  bankTransferSettlementAccountId: number | null;
  mobileWalletSettlementAccountId: number | null;
  otherSettlementAccountId: number | null;
  taxCodeId: number | null;
  taxAccountId: number | null;
  taxAccounts: Array<{ taxCodeId: number; accountId: number }>;
  inventoryAccountId: number | null;
  costOfGoodsSoldAccountId: number | null;
  loyaltyLiabilityAccountId: number | null;
  loyaltyExpenseAccountId: number | null;
  taxCalculationEnabled: boolean;
  loyaltyEnabled: boolean;
}

export interface PosSaleLine {
  itemId: number;
  description: string;
  revenueAccountId: number;
  taxCodeId: number | null;
  quantity: number;
  unitPrice: number;
}

export interface PosQuoteInput {
  partyId: number;
  saleDate: string;
  currencyCode: string;
  exchangeRate: number;
  lines: PosSaleLine[];
  discountType: 'None' | 'Percentage' | 'Fixed';
  discountValue: number;
  pointsToRedeem: number;
}

export interface PosQuote {
  subtotal: number | string;
  discountAmount: number | string;
  netTotal: number | string;
  taxTotal: number | string;
  grandTotal: number | string;
  amountDue: number | string;
  availablePoints: number;
  pointsRedeemed: number;
  pointsRedemptionAmount: number | string;
  pointsEarned: number;
}

export interface PosSaleResult {
  invoice: {
    id: number;
    invoiceNumber: string;
    grandTotal: number | string;
    currencyCode: string;
    lines: Array<{ description: string; quantity: number | string; grossAmount: number | string }>;
  };
  payments: Array<{
    id: number;
    paymentNumber: string;
    paymentMethod: string | null;
    amount: number | string;
    externalReference?: string | null;
  }>;
  discountAmount: number | string;
  pointsRedeemed: number;
  pointsRedemptionAmount: number | string;
  pointsEarned: number;
  pointsBalance: number;
  installmentSaleId?: number | null;
}

export interface SslCommerzCustomerDetails {
  email: string;
  phone: string;
  addressLine1: string;
  city: string;
  postalCode: string;
  country: string;
}

export interface StartSslCommerzPaymentInput {
  sale: PosSaleInput;
  customer: SslCommerzCustomerDetails;
}

export interface StartSslCommerzPaymentResult {
  transactionId: string;
  gatewayUrl: string;
}

export interface SslCommerzPaymentStatus {
  status: string;
  sale: PosSaleResult | null;
}

export interface StartStripePaymentInput {
  sale: PosSaleInput;
  stripeAmount: number;
  customerEmail?: string | null;
}

export interface StartStripePaymentResult {
  transactionId: string;
  gatewayUrl: string;
}

export interface StripePaymentStatus {
  status: string;
  sale: PosSaleResult | null;
}

export interface PosTender {
  method: 'Cash' | 'Card' | 'Bank transfer' | 'Mobile wallet' | 'Other';
  amount: number;
  settlementAccountId: number;
  externalReference?: string | null;
}

export interface PosSaleInput extends PosQuoteInput {
  invoiceNumber: string;
  paymentNumber: string;
  tenders: PosTender[];
  warehouseId: number;
  journalId: number;
  accountingPeriodId: number;
  receivableAccountId: number;
  taxAccounts: Array<{ taxCodeId: number; accountId: number }>;
  settlementAccountId: number;
  inventoryAccountId: number;
  costOfGoodsSoldAccountId: number;
  loyaltyLiabilityAccountId: number;
  loyaltyExpenseAccountId: number;
  installmentSale?: PosInstallmentSaleTerms;
}

export interface PosInstallmentSaleTerms {
  downPaymentAmount: number;
  installmentCount: number;
  cadence: 'Monthly' | 'Weekly';
}

@Injectable({ providedIn: 'root' })
export class PosApiService {
  constructor(private readonly http: HttpClient) {}

  loadItems(companyId: number): Observable<PosItem[]> {
    return this.withLoadTimeout(
      this.http.get<unknown>(this.companyUrl(companyId, 'items'))
        .pipe(map(value => rows(value, isItem, 'items'))),
      'inventory items',
    );
  }

  loadCategories(): Observable<PosCategory[]> {
    return this.withLoadTimeout(
      this.http.get<unknown>('/api/v1/item-categories')
        .pipe(map(value => rows(value, isCategory, 'item categories'))),
      'item categories',
    );
  }

  loadCompany(companyId: number): Observable<PosCompany> {
    return this.withLoadTimeout(
      this.http.get<PosCompany[]>('/api/v1/tenant/companies').pipe(
        map(companies => {
          const company = companies.find(option => option.id === companyId);
          if (!company) throw new Error('The selected company could not be found.');
          return company;
        }),
      ),
      'company list',
    );
  }

  loadCustomers(): Observable<{ customers: PosCustomer[]; walkInCustomer: PosCustomer }> {
    return forkJoin({
      parties: this.withLoadTimeout(
        this.http.get<unknown>('/api/v1/parties')
          .pipe(map(value => rows(value, isCustomer, 'customers and suppliers'))),
        'customer list',
      ),
      walkInCustomer: this.withLoadTimeout(
        this.http.post<PosCustomer>('/api/v1/parties/walk-in', {}),
        'walk-in customer',
      ),
    }).pipe(map(result => ({
      customers: result.parties.filter(party => party.isCustomer),
      walkInCustomer: result.walkInCustomer,
    })));
  }

  loadCustomersPage(companyId: number, page: number, pageSize: number, search: string): Observable<PosPage<PosCustomer>> {
    let params = new HttpParams()
      .set('page', page)
      .set('pageSize', pageSize)
      .set('isCustomer', true)
      .set('companyId', companyId);
    if (search.trim()) params = params.set('search', search.trim());
    return this.withLoadTimeout(
      this.http.get<unknown>('/api/v1/parties/page', { params })
        .pipe(map(value => pageResult(value, isCustomerWithLoyaltyPoints, 'customers'))),
      'customers',
    );
  }

  createCustomer(customer: CreatePosCustomerInput): Observable<PosCustomer> {
    return this.http.post<unknown>('/api/v1/parties', {
      ...customer,
      isCustomer: true,
      isSupplier: false,
      defaultCurrencyCode: null,
    }).pipe(map(value => {
      if (!isCustomer(value)) throw new Error('The created customer response contains an invalid record.');
      return value;
    }));
  }

  updateCustomer(customerId: number, customer: UpdatePosCustomerInput): Observable<PosCustomer> {
    return this.http.put<unknown>(`/api/v1/parties/${customerId}`, customer).pipe(map(value => {
      if (!isCustomer(value)) throw new Error('The updated customer response contains an invalid record.');
      return value;
    }));
  }

  loadSettings(companyId: number): Observable<PosSettings> {
    return this.withLoadTimeout(
      this.http.get<PosSettings>(this.companyUrl(companyId, 'pos/settings')),
      'register settings',
    );
  }

  getBalances(companyId: number): Observable<PosBalance[]> {
    return this.withLoadTimeout(
      this.http.get<unknown>(this.companyUrl(companyId, 'inventory/balances'))
        .pipe(map(value => rows(value, isBalance, 'stock balances'))),
      'stock balances',
    );
  }

  quote(companyId: number, payload: PosQuoteInput): Observable<PosQuote> {
    return this.http.post<PosQuote>(this.companyUrl(companyId, 'pos/quote'), payload);
  }

  checkout(companyId: number, payload: PosSaleInput): Observable<PosSaleResult> {
    return this.http.post<PosSaleResult>(this.companyUrl(companyId, 'pos/checkout'), payload);
  }

  loadStoreOrdersPage(companyId: number, page: number, pageSize: number): Observable<PosPage<PosStoreOrder>> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);
    return this.withLoadTimeout(
      this.http.get<unknown>(this.companyUrl(companyId, 'commerce/orders/page'), { params })
        .pipe(map(value => pageResult(value, isStoreOrder, 'store orders'))),
      'store orders',
    );
  }

  updateStoreOrderStatus(
    companyId: number,
    orderId: number,
    status: string,
    paymentReceived = false,
  ): Observable<PosStoreOrder> {
    return this.http.post<unknown>(
      this.companyUrl(companyId, `commerce/orders/${orderId}/status`),
      { status, paymentReceived },
    ).pipe(map(value => {
      if (!isStoreOrder(value)) throw new Error('The updated store order response is invalid.');
      return value;
    }));
  }

  loadSalesInvoicesPage(companyId: number, page: number, pageSize: number): Observable<PosPage<PosSalesInvoice>> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);
    return this.withLoadTimeout(
      this.http.get<unknown>(this.companyUrl(companyId, 'sales-invoices/page'), { params })
        .pipe(map(value => pageResult(value, isSalesInvoice, 'sales invoices'))),
      'sales invoices',
    );
  }

  loadSalesInvoice(companyId: number, invoiceId: number): Observable<PosSalesInvoiceDetails> {
    return this.withLoadTimeout(
      this.http.get<unknown>(this.companyUrl(companyId, `sales-invoices/${invoiceId}`))
        .pipe(map(value => {
          if (!isSalesInvoiceDetails(value)) throw new Error('The sales invoice details response is invalid.');
          return value;
        })),
      'sales invoice details',
    );
  }

  startSslCommerzPayment(
    companyId: number,
    payload: StartSslCommerzPaymentInput,
  ): Observable<StartSslCommerzPaymentResult> {
    return this.http.post<StartSslCommerzPaymentResult>(
      this.companyUrl(companyId, 'pos/sslcommerz'),
      payload,
    );
  }

  getSslCommerzPaymentStatus(
    companyId: number,
    transactionId: string,
  ): Observable<SslCommerzPaymentStatus> {
    return this.http.get<SslCommerzPaymentStatus>(
      this.companyUrl(companyId, `pos/sslcommerz/${encodeURIComponent(transactionId)}`),
    );
  }

  startStripePayment(
    companyId: number,
    payload: StartStripePaymentInput,
  ): Observable<StartStripePaymentResult> {
    return this.http.post<StartStripePaymentResult>(
      this.companyUrl(companyId, 'pos/stripe'),
      payload,
    );
  }

  getStripePaymentStatus(
    companyId: number,
    transactionId: string,
  ): Observable<StripePaymentStatus> {
    return this.http.get<StripePaymentStatus>(
      this.companyUrl(companyId, `pos/stripe/${encodeURIComponent(transactionId)}`),
    );
  }

  private withLoadTimeout<T>(request: Observable<T>, resource: string): Observable<T> {
    return this.withTimeout(request, `loading ${resource}`);
  }

  private withTimeout<T>(request: Observable<T>, operation: string): Observable<T> {
    return request.pipe(
      timeout({ first: REGISTER_DATA_TIMEOUT_MS }),
      catchError((error: unknown) => error instanceof TimeoutError
        ? throwError(() => new Error(`Timed out ${operation}. Check the API connection and retry.`))
        : throwError(() => error)),
      throwIfEmpty(() => new Error(`The request for ${operation} completed without a response.`)),
    );
  }

  private companyUrl(companyId: number, endpoint: string): string {
    return `/api/v1/companies/${companyId}/${endpoint}`;
  }
}

function rows<T>(value: unknown, isValid: (row: unknown) => row is T, label: string): T[] {
  const source = Array.isArray(value)
    ? value
    : isRecord(value) && Array.isArray(value['items'])
      ? value['items']
      : isRecord(value) && Array.isArray(value['accounts'])
        ? value['accounts']
        : null;
  if (!source) throw new Error(`The ${label} response has an unsupported format.`);
  if (!source.every(isValid)) throw new Error(`The ${label} response contains an invalid record.`);
  return source;
}

function pageResult<T>(value: unknown, isValid: (row: unknown) => row is T, label: string): PosPage<T> {
  if (!isRecord(value) ||
      !isSafeInteger(value['page']) ||
      !isSafeInteger(value['pageSize']) ||
      !isSafeInteger(value['totalCount']) ||
      !isSafeInteger(value['totalPages']) ||
      !Array.isArray(value['items'])) {
    throw new Error(`The ${label} page response has an unsupported format.`);
  }
  const items: T[] = [];
  for (const item of value['items']) {
    if (!isValid(item)) throw new Error(`The ${label} page response contains an invalid item.`);
    items.push(item);
  }
  return {
    items,
    page: value['page'],
    pageSize: value['pageSize'],
    totalCount: value['totalCount'],
    totalPages: value['totalPages'],
  };
}

function isStoreOrder(value: unknown): value is PosStoreOrder {
  if (!isRecord(value) || !Array.isArray(value['lines'])) return false;
  return Number.isSafeInteger(value['id']) &&
    typeof value['orderNumber'] === 'string' &&
    typeof value['status'] === 'string' &&
    typeof value['paymentMethod'] === 'string' &&
    typeof value['paymentStatus'] === 'string' &&
    typeof value['customerName'] === 'string' &&
    typeof value['customerEmail'] === 'string' &&
    typeof value['customerPhone'] === 'string' &&
    typeof value['addressLine1'] === 'string' &&
    isNullableString(value['addressLine2']) &&
    typeof value['city'] === 'string' &&
    isNullableString(value['region']) &&
    isNullableString(value['postalCode']) &&
    typeof value['countryCode'] === 'string' &&
    typeof value['currencyCode'] === 'string' &&
    isFiniteNumber(value['subtotal']) &&
    isFiniteNumber(value['discountTotal']) &&
    isFiniteNumber(value['shippingTotal']) &&
    isFiniteNumber(value['taxTotal']) &&
    isFiniteNumber(value['grandTotal']) &&
    typeof value['createdAt'] === 'string' &&
    isNullableString(value['fulfilledAt']) &&
    (value['salesInvoiceId'] === null || isSafeInteger(value['salesInvoiceId'])) &&
    typeof value['deliveryMethod'] === 'string' &&
    isNullableString(value['couponCode']) &&
    value['lines'].every(isStoreOrderLine);
}

function isStoreOrderLine(value: unknown): value is PosStoreOrderLine {
  return isRecord(value) &&
    Number.isSafeInteger(value['productId']) &&
    typeof value['sku'] === 'string' &&
    typeof value['name'] === 'string' &&
    isFiniteNumber(value['quantity']) &&
    isFiniteNumber(value['unitPrice']) &&
    isFiniteNumber(value['total']) &&
    (value['variantOptions'] === undefined ||
      value['variantOptions'] === null ||
      isStringRecord(value['variantOptions']));
}

function isSalesInvoice(value: unknown): value is PosSalesInvoice {
  return isRecord(value) &&
    Number.isSafeInteger(value['id']) &&
    Number.isSafeInteger(value['partyId']) &&
    typeof value['invoiceNumber'] === 'string' &&
    typeof value['invoiceDate'] === 'string' &&
    typeof value['dueDate'] === 'string' &&
    typeof value['currencyCode'] === 'string' &&
    isFiniteNumber(value['grandTotal']) &&
    isFiniteNumber(value['allocatedTotal']) &&
    isFiniteNumber(value['creditedTotal']) &&
    isFiniteNumber(value['refundedTotal']) &&
    typeof value['status'] === 'string' &&
    (value['customerName'] === undefined || isNullableString(value['customerName'])) &&
    (value['customerNumber'] === undefined || isNullableString(value['customerNumber']));
}

function isSalesInvoiceDetails(value: unknown): value is PosSalesInvoiceDetails {
  return isSalesInvoice(value) &&
    isRecord(value) &&
    isSafeInteger(value['companyId']) &&
    (value['journalEntryId'] === null || isSafeInteger(value['journalEntryId'])) &&
    isFiniteNumber(value['exchangeRate']) &&
    isFiniteNumber(value['netTotal']) &&
    isFiniteNumber(value['taxTotal']) &&
    Array.isArray(value['lines']) &&
    value['lines'].every(isSalesInvoiceLine);
}

function isSalesInvoiceLine(value: unknown): value is PosSalesInvoiceLine {
  return isRecord(value) &&
    isSafeInteger(value['id']) &&
    typeof value['description'] === 'string' &&
    isFiniteNumber(value['quantity']) &&
    isFiniteNumber(value['unitPrice']) &&
    isFiniteNumber(value['netAmount']) &&
    isFiniteNumber(value['taxRatePercent']) &&
    isFiniteNumber(value['taxAmount']) &&
    isFiniteNumber(value['grossAmount']);
}

function isFiniteNumber(value: unknown): value is number {
  return typeof value === 'number' && Number.isFinite(value);
}

function isSafeInteger(value: unknown): value is number {
  return typeof value === 'number' && Number.isSafeInteger(value);
}

function isNullableString(value: unknown): value is string | null {
  return value === null || typeof value === 'string';
}

function isStringRecord(value: unknown): value is Record<string, string> {
  return isRecord(value) && Object.values(value).every(item => typeof item === 'string');
}

function isItem(value: unknown): value is PosItem {
  if (!isRecord(value)) return false;
  return Number.isSafeInteger(value['id']) &&
    Number.isSafeInteger(value['categoryId']) &&
    typeof value['sku'] === 'string' &&
    typeof value['name'] === 'string' &&
    (value['description'] === null || typeof value['description'] === 'string') &&
    typeof value['baseUnitCode'] === 'string' &&
    (value['unitSellingPrice'] === null ||
      typeof value['unitSellingPrice'] === 'number' && Number.isFinite(value['unitSellingPrice'])) &&
    (value['sellingPriceCurrencyCode'] === null || typeof value['sellingPriceCurrencyCode'] === 'string') &&
    (value['imageUrl'] === null || typeof value['imageUrl'] === 'string') &&
    (value['variantOptions'] === undefined || value['variantOptions'] === null ||
      Array.isArray(value['variantOptions']) &&
        value['variantOptions'].every(option =>
          isRecord(option) &&
          typeof option['name'] === 'string' &&
          Array.isArray(option['values']) &&
          option['values'].every(optionValue => typeof optionValue === 'string')));
}

function isCategory(value: unknown): value is PosCategory {
  return isRecord(value) && Number.isSafeInteger(value['id']) &&
    typeof value['code'] === 'string' && typeof value['name'] === 'string';
}

function isBalance(value: unknown): value is PosBalance {
  if (!isRecord(value)) return false;
  const scalar = (item: unknown) => typeof item === 'string' || typeof item === 'number' && Number.isFinite(item);
  return scalar(value['itemId']) && scalar(value['warehouseId']) && scalar(value['quantity']);
}

function isCustomer(value: unknown): value is PosCustomer {
  return isRecord(value) && Number.isSafeInteger(value['id']) &&
    typeof value['partyNo'] === 'string' && typeof value['displayName'] === 'string' &&
    typeof value['isCustomer'] === 'boolean' &&
    (value['isSupplier'] === undefined || typeof value['isSupplier'] === 'boolean') &&
    (value['email'] === undefined || value['email'] === null || typeof value['email'] === 'string') &&
    (value['phone'] === undefined || value['phone'] === null || typeof value['phone'] === 'string') &&
    (value['defaultCurrencyCode'] === undefined || value['defaultCurrencyCode'] === null || typeof value['defaultCurrencyCode'] === 'string');
}

function isCustomerWithLoyaltyPoints(value: unknown): value is PosCustomer {
  return isCustomer(value) &&
    typeof value.loyaltyPoints === 'number' &&
    Number.isSafeInteger(value.loyaltyPoints) &&
    value.loyaltyPoints >= 0;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value);
}
