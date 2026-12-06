namespace Finora.Application.Reports;

public sealed record CashFlowAccountDto(
    long AccountId,
    string Code,
    string Name,
    string AccountType,
    string? CashFlowCategory,
    bool IsCashAccount);

public sealed record CashFlowCategoryRequest(string? Category);

public sealed record CashFlowCategoryDto(long AccountId, string? Category);

public sealed record CashFlowAccountBalanceDto(
    long AccountId,
    string Code,
    string AccountName,
    string BankName,
    decimal OpeningBalance,
    decimal CashChange,
    decimal ClosingBalance);

public sealed record CashFlowAccountFlowDto(
    long AccountId,
    string AccountCode,
    string AccountName,
    decimal Inflows,
    decimal Outflows,
    decimal Net);

public sealed record CashFlowSectionDto(
    string Category,
    decimal Inflows,
    decimal Outflows,
    decimal Net,
    IReadOnlyList<CashFlowAccountFlowDto> Accounts);

public sealed record DirectCashFlowDto(
    CashFlowSectionDto Operating,
    CashFlowSectionDto Investing,
    CashFlowSectionDto Financing,
    CashFlowSectionDto Unclassified,
    decimal NetCashIncrease);

public sealed record IndirectCashFlowDto(
    decimal NetIncome,
    decimal NonCashAdjustments,
    decimal WorkingCapitalAdjustments,
    decimal OperatingCashFlow,
    decimal InvestingCashFlow,
    decimal FinancingCashFlow,
    decimal UnclassifiedCashFlow,
    decimal UnclassifiedInflows,
    decimal UnclassifiedOutflows,
    decimal NetCashIncrease,
    decimal ActualCashMovement,
    decimal ReconciliationDifference);

public sealed record CashFlowReportDto(
    long CompanyId,
    string CurrencyCode,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<CashFlowAccountBalanceDto> CashAccounts,
    DirectCashFlowDto Direct,
    IndirectCashFlowDto Indirect,
    decimal OpeningBalance,
    decimal ClosingBalance,
    decimal ActualCashMovement);

public sealed record RetainedEarningsRollForwardDto(
    long CompanyId,
    string CurrencyCode,
    long FiscalYearId,
    DateOnly FiscalYearStart,
    DateOnly FiscalYearEnd,
    long RetainedEarningsAccountId,
    string RetainedEarningsAccountCode,
    string RetainedEarningsAccountName,
    decimal BeginningRetainedEarnings,
    decimal NetIncomeForYear,
    decimal OwnerDrawsOrDividends,
    decimal EndingRetainedEarnings,
    decimal ClosingBalanceVariance);

public sealed record TrialBalanceAccountDto(
    long AccountId,
    string AccountCode,
    string AccountName,
    string AccountType,
    decimal Debit,
    decimal Credit);

public sealed record TrialBalanceReportDto(
    long CompanyId,
    string CurrencyCode,
    DateOnly? From,
    DateOnly? To,
    IReadOnlyList<TrialBalanceAccountDto> Accounts,
    decimal TotalDebit,
    decimal TotalCredit);

public sealed record IncomeStatementAccountDto(
    long AccountId,
    string AccountCode,
    string AccountName,
    string AccountType,
    decimal Amount);

public sealed record IncomeStatementReportDto(
    long CompanyId,
    string CurrencyCode,
    DateOnly? From,
    DateOnly? To,
    IReadOnlyList<IncomeStatementAccountDto> Accounts,
    decimal TotalRevenue,
    decimal TotalExpenses,
    decimal NetIncome);

public sealed record BalanceSheetAccountDto(
    long? AccountId,
    string AccountCode,
    string AccountName,
    string AccountType,
    decimal Balance);

public sealed record BalanceSheetReportDto(
    long CompanyId,
    string CurrencyCode,
    DateOnly AsOfDate,
    IReadOnlyList<BalanceSheetAccountDto> Accounts,
    decimal TotalAssets,
    decimal TotalLiabilities,
    decimal TotalEquity,
    decimal CurrentEarnings,
    decimal TotalLiabilitiesAndEquity,
    decimal BalanceDifference);

public sealed record AgingDocumentDto(
    long DocumentId,
    string DocumentNumber,
    string PartyNumber,
    string PartyName,
    DateOnly DocumentDate,
    DateOnly DueDate,
    string CurrencyCode,
    decimal OriginalAmount,
    decimal OutstandingAmount,
    int DaysPastDue,
    string AgingBucket);

public sealed record AgingCurrencyTotalDto(
    string CurrencyCode,
    decimal Current,
    decimal Days1To30,
    decimal Days31To60,
    decimal Days61To90,
    decimal Over90Days,
    decimal Total);

public sealed record AgingReportDto(
    long CompanyId,
    string CompanyFunctionalCurrencyCode,
    DateOnly AsOfDate,
    IReadOnlyList<AgingDocumentDto> Documents,
    IReadOnlyList<AgingCurrencyTotalDto> TotalsByCurrency);

public sealed record InstallmentAgingRowDto(
    long InstallmentSaleId,
    string PlanNumber,
    long SalesInvoiceId,
    string InvoiceNumber,
    string PartyNumber,
    string PartyName,
    int Sequence,
    DateOnly DueDate,
    string CurrencyCode,
    decimal ScheduledAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    int DaysPastDue,
    string AgingBucket);

public sealed record InstallmentAgingReportDto(
    long CompanyId,
    string CompanyFunctionalCurrencyCode,
    DateOnly AsOfDate,
    IReadOnlyList<InstallmentAgingRowDto> Installments,
    IReadOnlyList<AgingCurrencyTotalDto> TotalsByCurrency);

public sealed record InventoryValuationRowDto(
    long ItemId,
    string Sku,
    string ItemName,
    long WarehouseId,
    string WarehouseName,
    string UnitCode,
    decimal QuantityOnHand,
    decimal AverageUnitCost,
    decimal InventoryValue);

public sealed record InventoryValuationReportDto(
    long CompanyId,
    string CurrencyCode,
    DateOnly AsOfDate,
    IReadOnlyList<InventoryValuationRowDto> Items,
    decimal TotalInventoryValue);

public sealed record InventoryMovementRowDto(
    long MovementId,
    string MovementNumber,
    string MovementType,
    DateOnly MovementDate,
    string Sku,
    string ItemName,
    string WarehouseName,
    decimal QuantityIn,
    decimal QuantityOut,
    decimal UnitCost,
    decimal TotalCost);

public sealed record InventoryMovementReportDto(
    long CompanyId,
    string CurrencyCode,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<InventoryMovementRowDto> Movements,
    decimal TotalCostIn,
    decimal TotalCostOut);

public sealed record TaxSummaryRowDto(
    string CurrencyCode,
    string TaxCode,
    string TaxCategory,
    string TransactionType,
    int DocumentCount,
    decimal TaxableAmount,
    decimal TaxAmount);

public sealed record TaxSummaryCurrencyTotalDto(
    string CurrencyCode,
    decimal TaxableSales,
    decimal OutputTax,
    decimal TaxablePurchases,
    decimal InputTax,
    decimal NetTax);

public sealed record TaxSummaryReportDto(
    long CompanyId,
    string CompanyFunctionalCurrencyCode,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<TaxSummaryRowDto> Rows,
    IReadOnlyList<TaxSummaryCurrencyTotalDto> TotalsByCurrency);

public sealed record TradingAnalysisPartyDto(
    long PartyId,
    string PartyNumber,
    string PartyName,
    string CurrencyCode,
    int DocumentCount,
    int AdjustmentCount,
    decimal NetAmount,
    decimal TaxAmount,
    decimal TotalAmount);

public sealed record TradingAnalysisCurrencyTotalDto(
    string CurrencyCode,
    int DocumentCount,
    int AdjustmentCount,
    decimal NetAmount,
    decimal TaxAmount,
    decimal TotalAmount);

public sealed record SalesPurchasingAnalysisReportDto(
    long CompanyId,
    string AnalysisType,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<TradingAnalysisPartyDto> Parties,
    IReadOnlyList<TradingAnalysisCurrencyTotalDto> TotalsByCurrency);

public sealed record CustomerStatementTransactionDto(
    DateOnly Date,
    string TransactionType,
    string Reference,
    string Description,
    decimal Amount,
    decimal Balance);

public sealed record CustomerStatementCurrencyDto(
    string CurrencyCode,
    decimal OpeningBalance,
    IReadOnlyList<CustomerStatementTransactionDto> Transactions,
    decimal ClosingBalance);

public sealed record CustomerStatementReportDto(
    long CompanyId,
    long CustomerId,
    string CustomerNumber,
    string CustomerName,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<CustomerStatementCurrencyDto> Currencies);

public sealed record FixedAssetDepreciationRowDto(
    long AssetId,
    string AssetNumber,
    string AssetName,
    DateOnly AcquisitionDate,
    DateOnly InServiceDate,
    DateOnly? DisposalDate,
    string Status,
    decimal AcquisitionCost,
    decimal ResidualValue,
    decimal AccumulatedDepreciation,
    decimal NetBookValue);

public sealed record FixedAssetDepreciationReportDto(
    long CompanyId,
    string CurrencyCode,
    DateOnly AsOfDate,
    IReadOnlyList<FixedAssetDepreciationRowDto> Assets,
    decimal TotalAcquisitionCost,
    decimal TotalAccumulatedDepreciation,
    decimal TotalNetBookValue);

public sealed class ReportValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("The report request is invalid.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}
