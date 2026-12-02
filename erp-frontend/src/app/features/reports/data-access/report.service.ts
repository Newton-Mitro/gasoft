import { HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../../core/api.service';
import {
  BalanceSheetReport,
  AgingReport,
  CashFlowReport,
  CashFlowClassification,
  CustomerStatementReport,
  FixedAssetDepreciationReport,
  InventoryMovementReport,
  InventoryValuationReport,
  InstallmentAgingReport,
  IncomeStatementReport,
  ReportFilters,
  RetainedEarningsRollForwardReport,
  SalesPurchasingAnalysisReport,
  TaxSummaryReport,
  TrialBalanceReport,
} from './report.model';

@Injectable({ providedIn: 'root' })
export class FinancialReportService {
  constructor(private readonly api: ApiService) {}

  getTrialBalance(filters: ReportFilters): Observable<TrialBalanceReport> {
    let params = new HttpParams();
    if (filters.fromDate) params = params.set('fromDate', filters.fromDate);
    if (filters.toDate) params = params.set('toDate', filters.toDate);
    return this.api.get<unknown>('reports/trial-balance', true, params).pipe(map(toTrialBalanceReport));
  }

  getIncomeStatement(filters: ReportFilters): Observable<IncomeStatementReport> {
    let params = new HttpParams();
    if (filters.fromDate) params = params.set('fromDate', filters.fromDate);
    if (filters.toDate) params = params.set('toDate', filters.toDate);
    return this.api.get<unknown>('reports/income-statement', true, params).pipe(map(toIncomeStatementReport));
  }

  getBalanceSheet(filters: ReportFilters): Observable<BalanceSheetReport> {
    let params = new HttpParams();
    if (filters.asOfDate) params = params.set('asOfDate', filters.asOfDate);
    return this.api.get<unknown>('reports/balance-sheet', true, params).pipe(map(toBalanceSheetReport));
  }

  getRetainedEarningsRollForward(fiscalYearId: number): Observable<RetainedEarningsRollForwardReport> {
    const params = new HttpParams().set('fiscalYearId', fiscalYearId.toString());
    return this.api.get<unknown>('reports/retained-earnings', true, params)
      .pipe(map(toRetainedEarningsRollForwardReport));
  }

  getCashFlow(filters: ReportFilters): Observable<CashFlowReport> {
    let params = new HttpParams();
    if (filters.fromDate) params = params.set('fromDate', filters.fromDate);
    if (filters.toDate) params = params.set('toDate', filters.toDate);
    return this.api.get<unknown>('reports/cash-flow', true, params).pipe(map(toCashFlowReport));
  }

  getCashFlowClassifications(): Observable<CashFlowClassification[]> {
    return this.api.get<unknown>('reports/cash-flow/accounts', true).pipe(map(toCashFlowClassifications));
  }

  updateCashFlowClassification(accountId: number, category: string | null): Observable<unknown> {
    return this.api.put(`reports/cash-flow/accounts/${accountId}`, { category }, true);
  }

  getReceivablesAging(asOfDate: string): Observable<AgingReport> {
    return this.getAgingReport('reports/receivables-aging', asOfDate);
  }

  getPayablesAging(asOfDate: string): Observable<AgingReport> {
    return this.getAgingReport('reports/payables-aging', asOfDate);
  }

  getInstallmentAging(asOfDate: string): Observable<InstallmentAgingReport> {
    const params = new HttpParams().set('asOfDate', asOfDate);
    return this.api.get<unknown>('reports/installment-aging', true, params).pipe(map(toInstallmentAgingReport));
  }

  getInventoryValuation(asOfDate: string): Observable<InventoryValuationReport> {
    const params = new HttpParams().set('asOfDate', asOfDate);
    return this.api.get<unknown>('reports/inventory-valuation', true, params).pipe(map(toInventoryValuationReport));
  }

  getInventoryMovements(filters: ReportFilters): Observable<InventoryMovementReport> {
    const params = dateRangeParams(filters);
    return this.api.get<unknown>('reports/inventory-movements', true, params).pipe(map(toInventoryMovementReport));
  }

  getTaxSummary(filters: ReportFilters): Observable<TaxSummaryReport> {
    const params = dateRangeParams(filters);
    return this.api.get<unknown>('reports/tax-summary', true, params).pipe(map(toTaxSummaryReport));
  }

  getSalesAnalysis(filters: ReportFilters): Observable<SalesPurchasingAnalysisReport> {
    const params = dateRangeParams(filters);
    return this.api.get<unknown>('reports/sales-analysis', true, params).pipe(map(value => toTradingAnalysisReport(value, 'Sales')));
  }

  getPurchasingAnalysis(filters: ReportFilters): Observable<SalesPurchasingAnalysisReport> {
    const params = dateRangeParams(filters);
    return this.api.get<unknown>('reports/purchasing-analysis', true, params)
      .pipe(map(value => toTradingAnalysisReport(value, 'Purchases')));
  }

  getCustomerStatement(customerId: number, filters: ReportFilters): Observable<CustomerStatementReport> {
    let params = dateRangeParams(filters).set('customerId', customerId);
    return this.api.get<unknown>('reports/customer-statement', true, params).pipe(map(toCustomerStatementReport));
  }

  getFixedAssetDepreciation(asOfDate: string): Observable<FixedAssetDepreciationReport> {
    const params = new HttpParams().set('asOfDate', asOfDate);
    return this.api.get<unknown>('reports/fixed-asset-depreciation', true, params)
      .pipe(map(toFixedAssetDepreciationReport));
  }

  private getAgingReport(endpoint: string, asOfDate: string): Observable<AgingReport> {
    const params = new HttpParams().set('asOfDate', asOfDate);
    return this.api.get<unknown>(endpoint, true, params).pipe(map(toAgingReport));
  }
}

function dateRangeParams(filters: ReportFilters): HttpParams {
  let params = new HttpParams();
  if (filters.fromDate) params = params.set('fromDate', filters.fromDate);
  if (filters.toDate) params = params.set('toDate', filters.toDate);
  return params;
}

function toTrialBalanceReport(value: unknown): TrialBalanceReport {
  if (!isRecord(value) ||
    !isPositiveId(value['companyId']) ||
    !isCurrencyCode(value['currencyCode']) ||
    !isNullableDate(value['from']) ||
    !isNullableDate(value['to']) ||
    !Array.isArray(value['accounts']) ||
    !value['accounts'].every(isTrialBalanceAccount) ||
    !isNumeric(value['totalDebit']) ||
    !isNumeric(value['totalCredit'])) {
    throw new Error('The trial balance response contains invalid report data.');
  }
  return value as unknown as TrialBalanceReport;
}

function toIncomeStatementReport(value: unknown): IncomeStatementReport {
  if (!isRecord(value) ||
    !isPositiveId(value['companyId']) ||
    !isCurrencyCode(value['currencyCode']) ||
    !isNullableDate(value['from']) ||
    !isNullableDate(value['to']) ||
    !Array.isArray(value['accounts']) ||
    !value['accounts'].every(isIncomeStatementAccount) ||
    !isNumeric(value['totalRevenue']) ||
    !isNumeric(value['totalExpenses']) ||
    !isNumeric(value['netIncome'])) {
    throw new Error('The income statement response contains invalid report data.');
  }
  return value as unknown as IncomeStatementReport;
}

function toBalanceSheetReport(value: unknown): BalanceSheetReport {
  if (!isRecord(value) ||
    !isPositiveId(value['companyId']) ||
    !isCurrencyCode(value['currencyCode']) ||
    !isDate(value['asOfDate']) ||
    !Array.isArray(value['accounts']) ||
    !value['accounts'].every(isBalanceSheetAccount) ||
    !isNumeric(value['totalAssets']) ||
    !isNumeric(value['totalLiabilities']) ||
    !isNumeric(value['totalEquity']) ||
    !isNumeric(value['currentEarnings']) ||
    !isNumeric(value['totalLiabilitiesAndEquity']) ||
    !isNumeric(value['balanceDifference'])) {
    throw new Error('The balance sheet response contains invalid report data.');
  }
  return value as unknown as BalanceSheetReport;
}

function toRetainedEarningsRollForwardReport(value: unknown): RetainedEarningsRollForwardReport {
  if (!isRecord(value) ||
    !isPositiveId(value['companyId']) ||
    !isCurrencyCode(value['currencyCode']) ||
    !isPositiveId(value['fiscalYearId']) ||
    !isDate(value['fiscalYearStart']) ||
    !isDate(value['fiscalYearEnd']) ||
    !isPositiveId(value['retainedEarningsAccountId']) ||
    typeof value['retainedEarningsAccountCode'] !== 'string' ||
    typeof value['retainedEarningsAccountName'] !== 'string' ||
    !isNumeric(value['beginningRetainedEarnings']) ||
    !isNumeric(value['netIncomeForYear']) ||
    !isNumeric(value['ownerDrawsOrDividends']) ||
    !isNumeric(value['endingRetainedEarnings']) ||
    !isNumeric(value['closingBalanceVariance'])) {
    throw new Error('The retained earnings roll-forward response contains invalid report data.');
  }
  return value as unknown as RetainedEarningsRollForwardReport;
}

function toCashFlowReport(value: unknown): CashFlowReport {
  if (!isRecord(value) ||
    !isPositiveId(value['companyId']) ||
    !isCurrencyCode(value['currencyCode']) ||
    !isDate(value['from']) ||
    !isDate(value['to']) ||
    !Array.isArray(value['cashAccounts']) ||
    !value['cashAccounts'].every(isCashFlowAccountBalance) ||
    !isDirectCashFlow(value['direct']) ||
    !isIndirectCashFlow(value['indirect']) ||
    !isNumeric(value['openingBalance']) ||
    !isNumeric(value['closingBalance']) ||
    !isNumeric(value['actualCashMovement'])) {
    throw new Error('The cash flow response contains invalid report data.');
  }
  return value as unknown as CashFlowReport;
}

function toCashFlowClassifications(value: unknown): CashFlowClassification[] {
  if (!Array.isArray(value) || !value.every(isCashFlowClassification)) {
    throw new Error('The cash flow classifications response contains invalid account data.');
  }
  return value as CashFlowClassification[];
}

function isCashFlowAccountBalance(value: unknown): boolean {
  return isRecord(value) &&
    isPositiveId(value['accountId']) &&
    typeof value['code'] === 'string' &&
    typeof value['accountName'] === 'string' &&
    typeof value['bankName'] === 'string' &&
    isNumeric(value['openingBalance']) &&
    isNumeric(value['cashChange']) &&
    isNumeric(value['closingBalance']);
}

function isCashFlowAccountFlow(value: unknown): boolean {
  return isRecord(value) &&
    typeof value['accountId'] === 'number' && Number.isSafeInteger(value['accountId']) && value['accountId'] >= 0 &&
    typeof value['accountCode'] === 'string' &&
    typeof value['accountName'] === 'string' &&
    isNumeric(value['inflows']) &&
    isNumeric(value['outflows']) &&
    isNumeric(value['net']);
}

function isCashFlowSection(value: unknown): boolean {
  return isRecord(value) &&
    typeof value['category'] === 'string' &&
    isNumeric(value['inflows']) &&
    isNumeric(value['outflows']) &&
    isNumeric(value['net']) &&
    Array.isArray(value['accounts']) &&
    value['accounts'].every(isCashFlowAccountFlow);
}

function isDirectCashFlow(value: unknown): boolean {
  return isRecord(value) &&
    isCashFlowSection(value['operating']) &&
    isCashFlowSection(value['investing']) &&
    isCashFlowSection(value['financing']) &&
    isCashFlowSection(value['unclassified']) &&
    isNumeric(value['netCashIncrease']);
}

function isIndirectCashFlow(value: unknown): boolean {
  return isRecord(value) &&
    isNumeric(value['netIncome']) &&
    isNumeric(value['nonCashAdjustments']) &&
    isNumeric(value['workingCapitalAdjustments']) &&
    isNumeric(value['operatingCashFlow']) &&
    isNumeric(value['investingCashFlow']) &&
    isNumeric(value['financingCashFlow']) &&
    isNumeric(value['unclassifiedCashFlow']) &&
    isNumeric(value['unclassifiedInflows']) &&
    isNumeric(value['unclassifiedOutflows']) &&
    isNumeric(value['netCashIncrease']) &&
    isNumeric(value['actualCashMovement']) &&
    isNumeric(value['reconciliationDifference']);
}

function isCashFlowClassification(value: unknown): boolean {
  return isRecord(value) &&
    isPositiveId(value['accountId']) &&
    typeof value['code'] === 'string' &&
    typeof value['name'] === 'string' &&
    typeof value['accountType'] === 'string' &&
    (value['cashFlowCategory'] === null || typeof value['cashFlowCategory'] === 'string') &&
    typeof value['isCashAccount'] === 'boolean';
}

function toAgingReport(value: unknown): AgingReport {
  if (!isRecord(value) ||
    !isPositiveId(value['companyId']) ||
    !isCurrencyCode(value['companyFunctionalCurrencyCode']) ||
    !isDate(value['asOfDate']) ||
    !Array.isArray(value['documents']) ||
    !value['documents'].every(isAgingDocument) ||
    !Array.isArray(value['totalsByCurrency']) ||
    !value['totalsByCurrency'].every(isAgingCurrencyTotal)) {
    throw new Error('The aging report response contains invalid report data.');
  }
  return value as unknown as AgingReport;
}

function toInstallmentAgingReport(value: unknown): InstallmentAgingReport {
  if (!isRecord(value) ||
    !isPositiveId(value['companyId']) ||
    !isCurrencyCode(value['companyFunctionalCurrencyCode']) ||
    !isDate(value['asOfDate']) ||
    !Array.isArray(value['installments']) ||
    !value['installments'].every(isInstallmentAgingRow) ||
    !Array.isArray(value['totalsByCurrency']) ||
    !value['totalsByCurrency'].every(isAgingCurrencyTotal)) {
    throw new Error('The installment aging report response contains invalid report data.');
  }
  return value as unknown as InstallmentAgingReport;
}

function toInventoryValuationReport(value: unknown): InventoryValuationReport {
  if (!isRecord(value) ||
    !isPositiveId(value['companyId']) ||
    !isCurrencyCode(value['currencyCode']) ||
    !isDate(value['asOfDate']) ||
    !Array.isArray(value['items']) ||
    !value['items'].every(isInventoryValuationItem) ||
    !isNumeric(value['totalInventoryValue'])) {
    throw new Error('The inventory valuation response contains invalid report data.');
  }
  return value as unknown as InventoryValuationReport;
}

function isInventoryValuationItem(value: unknown): boolean {
  return isRecord(value) &&
    isPositiveId(value['itemId']) &&
    typeof value['sku'] === 'string' &&
    typeof value['itemName'] === 'string' &&
    isPositiveId(value['warehouseId']) &&
    typeof value['warehouseName'] === 'string' &&
    typeof value['unitCode'] === 'string' &&
    isNumeric(value['quantityOnHand']) &&
    isNumeric(value['averageUnitCost']) &&
    isNumeric(value['inventoryValue']);
}

function toInventoryMovementReport(value: unknown): InventoryMovementReport {
  if (!isRecord(value) ||
    !isPositiveId(value['companyId']) ||
    !isCurrencyCode(value['currencyCode']) ||
    !isDate(value['from']) ||
    !isDate(value['to']) ||
    !Array.isArray(value['movements']) ||
    !value['movements'].every(isInventoryMovement) ||
    !isNumeric(value['totalCostIn']) ||
    !isNumeric(value['totalCostOut'])) {
    throw new Error('The inventory movements response contains invalid report data.');
  }
  return value as unknown as InventoryMovementReport;
}

function isInventoryMovement(value: unknown): boolean {
  return isRecord(value) &&
    isPositiveId(value['movementId']) &&
    typeof value['movementNumber'] === 'string' &&
    typeof value['movementType'] === 'string' &&
    isDate(value['movementDate']) &&
    typeof value['sku'] === 'string' &&
    typeof value['itemName'] === 'string' &&
    typeof value['warehouseName'] === 'string' &&
    isNumeric(value['quantityIn']) &&
    isNumeric(value['quantityOut']) &&
    isNumeric(value['unitCost']) &&
    isNumeric(value['totalCost']);
}

function toTaxSummaryReport(value: unknown): TaxSummaryReport {
  if (!isRecord(value) ||
    !isPositiveId(value['companyId']) ||
    !isCurrencyCode(value['companyFunctionalCurrencyCode']) ||
    !isDate(value['from']) ||
    !isDate(value['to']) ||
    !Array.isArray(value['rows']) ||
    !value['rows'].every(isTaxSummaryRow) ||
    !Array.isArray(value['totalsByCurrency']) ||
    !value['totalsByCurrency'].every(isTaxSummaryCurrencyTotal)) {
    throw new Error('The tax summary response contains invalid report data.');
  }
  return value as unknown as TaxSummaryReport;
}

function isTaxSummaryRow(value: unknown): boolean {
  return isRecord(value) &&
    isCurrencyCode(value['currencyCode']) &&
    typeof value['taxCode'] === 'string' &&
    typeof value['taxCategory'] === 'string' &&
    (value['transactionType'] === 'Sales' || value['transactionType'] === 'Purchases') &&
    Number.isSafeInteger(value['documentCount']) &&
    isNumeric(value['taxableAmount']) &&
    isNumeric(value['taxAmount']);
}

function isTaxSummaryCurrencyTotal(value: unknown): boolean {
  return isRecord(value) &&
    isCurrencyCode(value['currencyCode']) &&
    isNumeric(value['taxableSales']) &&
    isNumeric(value['outputTax']) &&
    isNumeric(value['taxablePurchases']) &&
    isNumeric(value['inputTax']) &&
    isNumeric(value['netTax']);
}

function toTradingAnalysisReport(
  value: unknown,
  expectedType: 'Sales' | 'Purchases',
): SalesPurchasingAnalysisReport {
  if (!isRecord(value) ||
    !isPositiveId(value['companyId']) ||
    value['analysisType'] !== expectedType ||
    !isDate(value['from']) ||
    !isDate(value['to']) ||
    !Array.isArray(value['parties']) ||
    !value['parties'].every(isTradingAnalysisParty) ||
    !Array.isArray(value['totalsByCurrency']) ||
    !value['totalsByCurrency'].every(isTradingAnalysisCurrencyTotal)) {
    throw new Error('The trading analysis response contains invalid report data.');
  }
  return value as unknown as SalesPurchasingAnalysisReport;
}

function isTradingAnalysisParty(value: unknown): boolean {
  return isRecord(value) &&
    isPositiveId(value['partyId']) &&
    typeof value['partyNumber'] === 'string' &&
    typeof value['partyName'] === 'string' &&
    isCurrencyCode(value['currencyCode']) &&
    Number.isSafeInteger(value['documentCount']) &&
    Number.isSafeInteger(value['adjustmentCount']) &&
    isNumeric(value['netAmount']) &&
    isNumeric(value['taxAmount']) &&
    isNumeric(value['totalAmount']);
}

function isTradingAnalysisCurrencyTotal(value: unknown): boolean {
  return isRecord(value) &&
    isCurrencyCode(value['currencyCode']) &&
    Number.isSafeInteger(value['documentCount']) &&
    Number.isSafeInteger(value['adjustmentCount']) &&
    isNumeric(value['netAmount']) &&
    isNumeric(value['taxAmount']) &&
    isNumeric(value['totalAmount']);
}

function toCustomerStatementReport(value: unknown): CustomerStatementReport {
  if (!isRecord(value) ||
    !isPositiveId(value['companyId']) ||
    !isPositiveId(value['customerId']) ||
    typeof value['customerNumber'] !== 'string' ||
    typeof value['customerName'] !== 'string' ||
    !isDate(value['from']) ||
    !isDate(value['to']) ||
    !Array.isArray(value['currencies']) ||
    !value['currencies'].every(isCustomerStatementCurrency)) {
    throw new Error('The customer statement response contains invalid report data.');
  }
  return value as unknown as CustomerStatementReport;
}

function isCustomerStatementCurrency(value: unknown): boolean {
  return isRecord(value) &&
    isCurrencyCode(value['currencyCode']) &&
    isNumeric(value['openingBalance']) &&
    Array.isArray(value['transactions']) &&
    value['transactions'].every(isCustomerStatementTransaction) &&
    isNumeric(value['closingBalance']);
}

function isCustomerStatementTransaction(value: unknown): boolean {
  return isRecord(value) &&
    isDate(value['date']) &&
    typeof value['transactionType'] === 'string' &&
    typeof value['reference'] === 'string' &&
    typeof value['description'] === 'string' &&
    isNumeric(value['amount']) &&
    isNumeric(value['balance']);
}

function toFixedAssetDepreciationReport(value: unknown): FixedAssetDepreciationReport {
  if (!isRecord(value) ||
    !isPositiveId(value['companyId']) ||
    !isCurrencyCode(value['currencyCode']) ||
    !isDate(value['asOfDate']) ||
    !Array.isArray(value['assets']) ||
    !value['assets'].every(isFixedAssetDepreciationAsset) ||
    !isNumeric(value['totalAcquisitionCost']) ||
    !isNumeric(value['totalAccumulatedDepreciation']) ||
    !isNumeric(value['totalNetBookValue'])) {
    throw new Error('The fixed asset depreciation response contains invalid report data.');
  }
  return value as unknown as FixedAssetDepreciationReport;
}

function isFixedAssetDepreciationAsset(value: unknown): boolean {
  return isRecord(value) &&
    isPositiveId(value['assetId']) &&
    typeof value['assetNumber'] === 'string' &&
    typeof value['assetName'] === 'string' &&
    isDate(value['acquisitionDate']) &&
    isDate(value['inServiceDate']) &&
    (value['disposalDate'] === null || isDate(value['disposalDate'])) &&
    typeof value['status'] === 'string' &&
    isNumeric(value['acquisitionCost']) &&
    isNumeric(value['residualValue']) &&
    isNumeric(value['accumulatedDepreciation']) &&
    isNumeric(value['netBookValue']);
}

function isInstallmentAgingRow(value: unknown): boolean {
  return isRecord(value) &&
    isPositiveId(value['installmentSaleId']) &&
    typeof value['planNumber'] === 'string' &&
    isPositiveId(value['salesInvoiceId']) &&
    typeof value['invoiceNumber'] === 'string' &&
    typeof value['partyNumber'] === 'string' &&
    typeof value['partyName'] === 'string' &&
    Number.isSafeInteger(value['sequence']) &&
    isDate(value['dueDate']) &&
    isCurrencyCode(value['currencyCode']) &&
    isNumeric(value['scheduledAmount']) &&
    isNumeric(value['paidAmount']) &&
    isNumeric(value['remainingAmount']) &&
    Number.isSafeInteger(value['daysPastDue']) &&
    ['Current', '1-30 days', '31-60 days', '61-90 days', 'Over 90 days'].includes(String(value['agingBucket']));
}

function isAgingDocument(value: unknown): boolean {
  return isRecord(value) &&
    isPositiveId(value['documentId']) &&
    typeof value['documentNumber'] === 'string' &&
    typeof value['partyNumber'] === 'string' &&
    typeof value['partyName'] === 'string' &&
    isDate(value['documentDate']) &&
    isDate(value['dueDate']) &&
    isCurrencyCode(value['currencyCode']) &&
    isNumeric(value['originalAmount']) &&
    isNumeric(value['outstandingAmount']) &&
    Number.isSafeInteger(value['daysPastDue']) &&
    ['Current', '1-30 days', '31-60 days', '61-90 days', 'Over 90 days'].includes(String(value['agingBucket']));
}

function isAgingCurrencyTotal(value: unknown): boolean {
  return isRecord(value) &&
    isCurrencyCode(value['currencyCode']) &&
    isNumeric(value['current']) &&
    isNumeric(value['days1To30']) &&
    isNumeric(value['days31To60']) &&
    isNumeric(value['days61To90']) &&
    isNumeric(value['over90Days']) &&
    isNumeric(value['total']);
}

function isTrialBalanceAccount(value: unknown): boolean {
  return isReportAccount(value) && isNumeric(value['debit']) && isNumeric(value['credit']);
}

function isIncomeStatementAccount(value: unknown): boolean {
  return isReportAccount(value) && isNumeric(value['amount']);
}

function isBalanceSheetAccount(value: unknown): boolean {
  return isReportAccount(value) && isNumeric(value['balance']);
}

function isReportAccount(value: unknown): value is Record<string, unknown> {
  return isRecord(value) &&
    (value['accountId'] === null || isPositiveId(value['accountId'])) &&
    typeof value['accountCode'] === 'string' &&
    typeof value['accountName'] === 'string' &&
    typeof value['accountType'] === 'string';
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return Boolean(value && typeof value === 'object' && !Array.isArray(value));
}

function isPositiveId(value: unknown): value is number {
  return typeof value === 'number' && Number.isSafeInteger(value) && value > 0;
}

function isNumeric(value: unknown): value is number {
  return typeof value === 'number' && Number.isFinite(value);
}

function isCurrencyCode(value: unknown): value is string {
  return typeof value === 'string' && /^[A-Z]{3}$/.test(value);
}

function isNullableDate(value: unknown): value is string | null {
  return value === null || isDate(value);
}

function isDate(value: unknown): value is string {
  return typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value);
}
