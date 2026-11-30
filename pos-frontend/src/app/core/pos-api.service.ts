import { HttpClient } from '@angular/common/http';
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
  sku: string;
  name: string;
  baseUnitCode: string;
  unitSellingPrice: number | null;
  sellingPriceCurrencyCode: string | null;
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
  email?: string | null;
  phone?: string | null;
}

export interface PosChoice {
  value: number;
  label: string;
}

export interface PosPeriod extends PosChoice {
  startsOn: string;
  endsOn: string;
  status: string;
}

export interface PosCompany {
  id: number;
  legalName: string;
  functionalCurrencyCode: string;
}

export interface PosSettings {
  warehouseId: number | null;
  journalId: number | null;
  accountingPeriodId: number | null;
  revenueAccountId: number | null;
  receivableAccountId: number | null;
  settlementAccountId: number | null;
  cardSettlementAccountId: number | null;
  bankTransferSettlementAccountId: number | null;
  mobileWalletSettlementAccountId: number | null;
  otherSettlementAccountId: number | null;
  taxCodeId: number | null;
  taxAccountId: number | null;
  inventoryAccountId: number | null;
  costOfGoodsSoldAccountId: number | null;
  loyaltyLiabilityAccountId: number | null;
  loyaltyExpenseAccountId: number | null;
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
  payments: Array<{ id: number; paymentNumber: string; paymentMethod: string | null; amount: number | string }>;
  discountAmount: number | string;
  pointsRedeemed: number;
  pointsRedemptionAmount: number | string;
  pointsEarned: number;
  pointsBalance: number;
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

export interface PosTender {
  method: 'Cash' | 'Card' | 'Bank transfer' | 'Mobile wallet' | 'Other';
  amount: number;
  settlementAccountId: number;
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
}

export interface PosSetupOptions {
  settings: PosSettings;
  warehouses: PosChoice[];
  journals: PosChoice[];
  periods: PosPeriod[];
  revenueAccounts: PosChoice[];
  assetAccounts: PosChoice[];
  liabilityAccounts: PosChoice[];
  expenseAccounts: PosChoice[];
  taxCodes: PosChoice[];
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

  loadSetupOptions(companyId: number): Observable<PosSetupOptions> {
    return forkJoin({
      settings: this.withLoadTimeout(
        this.http.get<PosSettings>(this.companyUrl(companyId, 'pos/settings')),
        'register settings',
      ),
      warehouses: this.withLoadTimeout(
        this.companyRows(companyId, 'warehouses', 'warehouses').pipe(map(toChoices)),
        'warehouse list',
      ),
      journals: this.withLoadTimeout(
        this.companyRows(companyId, 'journals', 'journals').pipe(map(toChoices)),
        'journal list',
      ),
      periods: this.withLoadTimeout(
        this.companyRows(companyId, 'accounting-periods', 'periods').pipe(map(toPeriods)),
        'accounting periods',
      ),
      accounts: this.withLoadTimeout(
        this.companyRows(companyId, 'accounts', 'accounts'),
        'accounts',
      ),
      groups: this.withLoadTimeout(
        this.companyRows(companyId, 'account-groups', 'account groups'),
        'account groups',
      ),
      taxReference: this.withLoadTimeout(
        this.http.get<unknown>(this.companyUrl(companyId, 'tax-reference')),
        'tax reference',
      ),
    }).pipe(map(result => {
      const groupTypes = new Map(result.groups.map(group => [Number(group['id']), group['accountType']]));
      const accounts = result.accounts.filter(isPostingAccount);
      const choices = (type: string): PosChoice[] => accounts
        .filter(account => groupTypes.get(Number(account['accountGroupId'])) === type)
        .map(account => ({
          value: Number(account['id']),
          label: `${account['code']} · ${account['name']}`,
        }));
      const taxReference = asRecord(result.taxReference);
      const taxCodes = Array.isArray(taxReference['codes'])
        ? taxReference['codes'].filter(isRecord).map(row => ({
            value: Number(row['id']),
            label: `${row['code']} · ${row['taxType']}`,
          })).filter(option => Number.isSafeInteger(option.value) && option.value > 0)
        : [];
      return {
        settings: result.settings,
        warehouses: result.warehouses,
        journals: result.journals,
        periods: result.periods,
        revenueAccounts: choices('Revenue'),
        assetAccounts: choices('Asset'),
        liabilityAccounts: choices('Liability'),
        expenseAccounts: choices('Expense'),
        taxCodes,
      };
    }));
  }

  saveSettings(companyId: number, settings: PosSettings): Observable<PosSettings> {
    return this.withTimeout(
      this.http.put<PosSettings>(this.companyUrl(companyId, 'pos/settings'), settings),
      'saving register settings',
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

  private companyRows(companyId: number, endpoint: string, label: string): Observable<Record<string, unknown>[]> {
    return this.http.get<unknown>(this.companyUrl(companyId, endpoint)).pipe(map(value => rows(value, isRecord, label)));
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

function toPeriods(source: Record<string, unknown>[]): PosPeriod[] {
  return source.map(row => {
    const value = Number(row['id']);
    const startsOn = row['startsOn'];
    const endsOn = row['endsOn'];
    const status = row['status'];
    if (!Number.isSafeInteger(value) || typeof startsOn !== 'string' ||
        typeof endsOn !== 'string' || typeof status !== 'string') {
      throw new Error('The accounting periods response contains an invalid record.');
    }
    return { value, label: `${startsOn.slice(0, 10)} – ${endsOn.slice(0, 10)} · ${status}`, startsOn, endsOn, status };
  });
}

function toChoices(source: Record<string, unknown>[]): PosChoice[] {
  return source.map(row => {
    const value = Number(row['id']);
    if (!Number.isSafeInteger(value) || typeof row['code'] !== 'string' ||
        typeof row['name'] !== 'string') {
      throw new Error('A register option response contains an invalid record.');
    }
    return { value, label: `${row['code']} · ${row['name']}` };
  });
}

function isItem(value: unknown): value is PosItem {
  if (!isRecord(value)) return false;
  return Number.isSafeInteger(value['id']) &&
    typeof value['sku'] === 'string' &&
    typeof value['name'] === 'string' &&
    typeof value['baseUnitCode'] === 'string' &&
    (value['unitSellingPrice'] === null ||
      typeof value['unitSellingPrice'] === 'number' && Number.isFinite(value['unitSellingPrice'])) &&
    (value['sellingPriceCurrencyCode'] === null || typeof value['sellingPriceCurrencyCode'] === 'string');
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
    (value['email'] === undefined || value['email'] === null || typeof value['email'] === 'string') &&
    (value['phone'] === undefined || value['phone'] === null || typeof value['phone'] === 'string');
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value);
}

function asRecord(value: unknown): Record<string, unknown> {
  return isRecord(value) ? value : {};
}

function isPostingAccount(value: Record<string, unknown>): boolean {
  return value['isActive'] === true && value['allowPosting'] === true &&
    typeof value['code'] === 'string' && typeof value['name'] === 'string' &&
    Number.isSafeInteger(Number(value['id']));
}
