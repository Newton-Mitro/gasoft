using System.Text.Json;
using Finora.Application.Billing;
using Finora.Application.Reports;
using Microsoft.EntityFrameworkCore;

namespace Finora.Infrastructure.Persistence;

public sealed partial class ReportingService
{
    public async Task<InventoryValuationReportDto?> GetInventoryValuationAsync(
        long companyId,
        DateOnly asOfDate,
        CancellationToken cancellationToken)
    {
        var currency = await GetCompanyCurrencyAsync(companyId, cancellationToken);
        if (currency is null) return null;

        var sources = await (
            from movement in db.StockMovements.AsNoTracking()
            join item in db.Items.AsNoTracking()
                on new { movement.TenantId, ItemId = movement.ItemId }
                equals new { item.TenantId, ItemId = item.Id }
            join warehouse in db.Warehouses.AsNoTracking()
                on new { movement.TenantId, movement.CompanyId, WarehouseId = movement.WarehouseId }
                equals new { warehouse.TenantId, warehouse.CompanyId, WarehouseId = warehouse.Id }
            where movement.CompanyId == companyId && movement.MovementDate <= asOfDate
            group movement by new
            {
                movement.ItemId,
                item.Sku,
                item.Name,
                item.BaseUnitCode,
                movement.WarehouseId,
                WarehouseName = warehouse.Name
            }
            into grouped
            select new
            {
                grouped.Key.ItemId,
                grouped.Key.Sku,
                ItemName = grouped.Key.Name,
                grouped.Key.BaseUnitCode,
                grouped.Key.WarehouseId,
                grouped.Key.WarehouseName,
                Quantity = grouped.Sum(item => item.QuantityIn - item.QuantityOut),
                Value = grouped.Sum(item =>
                    item.QuantityIn > 0 ? item.TotalCost :
                    item.QuantityOut > 0 ? -item.TotalCost : 0)
            }).ToListAsync(cancellationToken);

        var rows = sources
            .Where(item => item.Quantity != 0 || item.Value != 0)
            .OrderBy(item => item.Sku)
            .ThenBy(item => item.WarehouseName)
            .Select(item => new InventoryValuationRowDto(
                item.ItemId,
                item.Sku,
                item.ItemName,
                item.WarehouseId,
                item.WarehouseName,
                item.BaseUnitCode,
                item.Quantity,
                item.Quantity == 0
                    ? 0
                    : decimal.Round(item.Value / item.Quantity, 6, MidpointRounding.AwayFromZero),
                item.Value))
            .ToArray();

        return new InventoryValuationReportDto(
            companyId, currency, asOfDate, rows, rows.Sum(item => item.InventoryValue));
    }

    public async Task<InventoryMovementReportDto?> GetInventoryMovementsAsync(
        long companyId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        EnsureDateRange(fromDate, toDate);
        var currency = await GetCompanyCurrencyAsync(companyId, cancellationToken);
        if (currency is null) return null;

        var movements = await (
            from movement in db.StockMovements.AsNoTracking()
            join item in db.Items.AsNoTracking()
                on new { movement.TenantId, ItemId = movement.ItemId }
                equals new { item.TenantId, ItemId = item.Id }
            join warehouse in db.Warehouses.AsNoTracking()
                on new { movement.TenantId, movement.CompanyId, WarehouseId = movement.WarehouseId }
                equals new { warehouse.TenantId, warehouse.CompanyId, WarehouseId = warehouse.Id }
            where movement.CompanyId == companyId &&
                  movement.MovementDate >= fromDate && movement.MovementDate <= toDate
            orderby movement.MovementDate descending, movement.MovementNumber
            select new InventoryMovementRowDto(
                movement.Id,
                movement.MovementNumber,
                movement.MovementType,
                movement.MovementDate,
                item.Sku,
                item.Name,
                warehouse.Name,
                movement.QuantityIn,
                movement.QuantityOut,
                movement.UnitCost,
                movement.TotalCost))
            .ToListAsync(cancellationToken);

        return new InventoryMovementReportDto(
            companyId,
            currency,
            fromDate,
            toDate,
            movements,
            movements.Where(item => item.QuantityIn > 0).Sum(item => item.TotalCost),
            movements.Where(item => item.QuantityOut > 0).Sum(item => item.TotalCost));
    }

    public async Task<TaxSummaryReportDto?> GetTaxSummaryAsync(
        long companyId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        EnsureDateRange(fromDate, toDate);
        var currency = await GetCompanyCurrencyAsync(companyId, cancellationToken);
        if (currency is null) return null;

        var sources = new List<TaxLineSource>();
        sources.AddRange(await (
            from line in db.SalesInvoiceLines.AsNoTracking()
            join invoice in db.SalesInvoices.AsNoTracking()
                on new { line.TenantId, line.CompanyId, InvoiceId = line.SalesInvoiceId }
                equals new { invoice.TenantId, invoice.CompanyId, InvoiceId = invoice.Id }
            where line.CompanyId == companyId &&
                  invoice.Status == "Posted" &&
                  invoice.InvoiceDate >= fromDate && invoice.InvoiceDate <= toDate
            select new TaxLineSource(
                line.TaxCodeId,
                line.TaxComponentsJson,
                line.TaxRatePercent,
                line.TaxAmount,
                invoice.CurrencyCode,
                "Sales",
                "Sales invoice",
                invoice.Id,
                line.NetAmount))
            .ToListAsync(cancellationToken));
        sources.AddRange(await (
            from line in db.SalesCreditNoteLines.AsNoTracking()
            join note in db.SalesCreditNotes.AsNoTracking()
                on new { line.TenantId, line.CompanyId, NoteId = line.SalesCreditNoteId }
                equals new { note.TenantId, note.CompanyId, NoteId = note.Id }
            join invoice in db.SalesInvoices.AsNoTracking()
                on new { note.TenantId, note.CompanyId, InvoiceId = note.SalesInvoiceId }
                equals new { invoice.TenantId, invoice.CompanyId, InvoiceId = invoice.Id }
            where line.CompanyId == companyId &&
                  note.Status == "Posted" &&
                  note.CreditNoteDate >= fromDate && note.CreditNoteDate <= toDate
            select new TaxLineSource(
                line.TaxCodeId,
                line.TaxComponentsJson,
                line.TaxRatePercent,
                line.TaxAmount,
                invoice.CurrencyCode,
                "Sales",
                "Sales credit note",
                note.Id,
                -line.NetAmount))
            .ToListAsync(cancellationToken));
        sources.AddRange(await (
            from line in db.PurchaseBillLines.AsNoTracking()
            join bill in db.PurchaseBills.AsNoTracking()
                on new { line.TenantId, line.CompanyId, BillId = line.PurchaseBillId }
                equals new { bill.TenantId, bill.CompanyId, BillId = bill.Id }
            where line.CompanyId == companyId &&
                  bill.Status == "Posted" &&
                  bill.BillDate >= fromDate && bill.BillDate <= toDate
            select new TaxLineSource(
                line.TaxCodeId,
                line.TaxComponentsJson,
                line.TaxRatePercent,
                line.TaxAmount,
                bill.CurrencyCode,
                "Purchases",
                "Purchase bill",
                bill.Id,
                line.NetAmount))
            .ToListAsync(cancellationToken));

        sources = sources.SelectMany(source =>
            GetTaxComponents(source).Select(component => source with
            {
                TaxCodeId = component.TaxCodeId,
                TaxAmount = source.DocumentType == "Sales credit note"
                    ? -component.Amount
                    : component.Amount
            })).ToList();
        var taxCodeIds = sources
            .Where(item => item.TaxCodeId.HasValue)
            .Select(item => item.TaxCodeId!.Value)
            .Distinct()
            .ToArray();
        var taxCodes = await (
            from code in db.TaxCodes.AsNoTracking()
            join category in db.TaxCategories.AsNoTracking() on code.CategoryId equals category.Id
            where taxCodeIds.Contains(code.Id)
            select new { code.Id, code.Code, CategoryName = category.Name })
            .ToDictionaryAsync(item => item.Id, cancellationToken);
        var rows = sources
            .Where(source => source.TaxCodeId.HasValue && taxCodes.ContainsKey(source.TaxCodeId.Value))
            .GroupBy(source => new
            {
                source.CurrencyCode,
                TaxCode = taxCodes[source.TaxCodeId!.Value].Code,
                TaxCategory = taxCodes[source.TaxCodeId.Value].CategoryName,
                source.TransactionType
            })
            .OrderBy(group => group.Key.CurrencyCode)
            .ThenBy(group => group.Key.TransactionType)
            .ThenBy(group => group.Key.TaxCode)
            .Select(group => new TaxSummaryRowDto(
                group.Key.CurrencyCode,
                group.Key.TaxCode,
                group.Key.TaxCategory,
                group.Key.TransactionType,
                group.Select(item => (item.DocumentType, item.DocumentId)).Distinct().Count(),
                group.Sum(item => item.TaxableAmount),
                group.Sum(item => item.TaxAmount)))
            .ToArray();
        var totals = rows.GroupBy(row => row.CurrencyCode)
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var sales = group.Where(row => row.TransactionType == "Sales").ToArray();
                var purchases = group.Where(row => row.TransactionType == "Purchases").ToArray();
                var outputTax = sales.Sum(row => row.TaxAmount);
                var inputTax = purchases.Sum(row => row.TaxAmount);
                return new TaxSummaryCurrencyTotalDto(
                    group.Key,
                    sales.Sum(row => row.TaxableAmount),
                    outputTax,
                    purchases.Sum(row => row.TaxableAmount),
                    inputTax,
                    outputTax - inputTax);
            })
            .ToArray();

        return new TaxSummaryReportDto(companyId, currency, fromDate, toDate, rows, totals);
    }

    public Task<SalesPurchasingAnalysisReportDto?> GetSalesAnalysisAsync(
        long companyId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken) =>
        GetTradingAnalysisAsync(companyId, "Sales", fromDate, toDate, cancellationToken);

    public Task<SalesPurchasingAnalysisReportDto?> GetPurchasingAnalysisAsync(
        long companyId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken) =>
        GetTradingAnalysisAsync(companyId, "Purchases", fromDate, toDate, cancellationToken);

    private async Task<SalesPurchasingAnalysisReportDto?> GetTradingAnalysisAsync(
        long companyId,
        string analysisType,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        EnsureDateRange(fromDate, toDate);
        var currency = await GetCompanyCurrencyAsync(companyId, cancellationToken);
        if (currency is null) return null;

        var sources = new List<TradingAnalysisSource>();
        if (analysisType == "Sales")
        {
            sources.AddRange(await (
                from invoice in db.SalesInvoices.AsNoTracking()
                join party in db.Parties.AsNoTracking() on invoice.CustomerId equals party.Id
                where invoice.CompanyId == companyId && invoice.Status == "Posted" &&
                      invoice.InvoiceDate >= fromDate && invoice.InvoiceDate <= toDate
                select new TradingAnalysisSource(
                    party.Id, party.PartyNo, party.DisplayName, invoice.CurrencyCode,
                    1, 0, invoice.NetTotal, invoice.TaxTotal, invoice.GrandTotal))
                .ToListAsync(cancellationToken));
            sources.AddRange(await (
                from note in db.SalesCreditNotes.AsNoTracking()
                join invoice in db.SalesInvoices.AsNoTracking()
                    on new { note.TenantId, note.CompanyId, InvoiceId = note.SalesInvoiceId }
                    equals new { invoice.TenantId, invoice.CompanyId, InvoiceId = invoice.Id }
                join party in db.Parties.AsNoTracking() on invoice.CustomerId equals party.Id
                where note.CompanyId == companyId && note.Status == "Posted" &&
                      note.CreditNoteDate >= fromDate && note.CreditNoteDate <= toDate
                select new TradingAnalysisSource(
                    party.Id, party.PartyNo, party.DisplayName, invoice.CurrencyCode,
                    0, 1, -note.NetTotal, -note.TaxTotal, -note.GrandTotal))
                .ToListAsync(cancellationToken));
        }
        else
        {
            sources.AddRange(await (
                from bill in db.PurchaseBills.AsNoTracking()
                join party in db.Parties.AsNoTracking() on bill.SupplierId equals party.Id
                where bill.CompanyId == companyId && bill.Status == "Posted" &&
                      bill.BillDate >= fromDate && bill.BillDate <= toDate
                select new TradingAnalysisSource(
                    party.Id, party.PartyNo, party.DisplayName, bill.CurrencyCode,
                    1, 0, bill.NetTotal, bill.TaxTotal, bill.GrandTotal))
                .ToListAsync(cancellationToken));
        }

        var parties = sources
            .GroupBy(item => new { item.PartyId, item.PartyNumber, item.PartyName, item.CurrencyCode })
            .OrderBy(group => group.Key.CurrencyCode)
            .ThenBy(group => group.Key.PartyName)
            .Select(group => new TradingAnalysisPartyDto(
                group.Key.PartyId,
                group.Key.PartyNumber,
                group.Key.PartyName,
                group.Key.CurrencyCode,
                group.Sum(item => item.DocumentCount),
                group.Sum(item => item.AdjustmentCount),
                group.Sum(item => item.NetAmount),
                group.Sum(item => item.TaxAmount),
                group.Sum(item => item.TotalAmount)))
            .ToArray();
        var totals = parties.GroupBy(item => item.CurrencyCode)
            .OrderBy(group => group.Key)
            .Select(group => new TradingAnalysisCurrencyTotalDto(
                group.Key,
                group.Sum(item => item.DocumentCount),
                group.Sum(item => item.AdjustmentCount),
                group.Sum(item => item.NetAmount),
                group.Sum(item => item.TaxAmount),
                group.Sum(item => item.TotalAmount)))
            .ToArray();

        return new SalesPurchasingAnalysisReportDto(companyId, analysisType, fromDate, toDate, parties, totals);
    }

    public async Task<CustomerStatementReportDto?> GetCustomerStatementAsync(
        long companyId,
        long customerId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        EnsureDateRange(fromDate, toDate);
        if (customerId <= 0)
            throw ReportValidation("customerId", "Choose a valid customer.");
        if (await GetCompanyCurrencyAsync(companyId, cancellationToken) is null)
            return null;

        var customer = await db.Parties.AsNoTracking()
            .Where(party => party.Id == customerId && party.IsCustomer)
            .Select(party => new { party.PartyNo, party.DisplayName })
            .SingleOrDefaultAsync(cancellationToken);
        if (customer is null) return null;

        var sources = new List<CustomerStatementSource>();
        sources.AddRange(await db.SalesInvoices.AsNoTracking()
            .Where(invoice => invoice.CompanyId == companyId && invoice.CustomerId == customerId &&
                              invoice.Status == "Posted" && invoice.InvoiceDate <= toDate)
            .Select(invoice => new CustomerStatementSource(
                invoice.InvoiceDate, 0, invoice.CurrencyCode, "Invoice", invoice.InvoiceNumber,
                "Sales invoice", invoice.GrandTotal))
            .ToListAsync(cancellationToken));
        sources.AddRange(await (
            from allocation in db.PaymentAllocations.AsNoTracking()
            join payment in db.Payments.AsNoTracking()
                on new { allocation.TenantId, allocation.CompanyId, allocation.PaymentId }
                equals new { payment.TenantId, payment.CompanyId, PaymentId = payment.Id }
            join invoice in db.SalesInvoices.AsNoTracking()
                on new { allocation.TenantId, allocation.CompanyId, InvoiceId = allocation.SalesInvoiceId }
                equals new { invoice.TenantId, invoice.CompanyId, InvoiceId = (long?)invoice.Id }
            where allocation.CompanyId == companyId && invoice.CustomerId == customerId &&
                  payment.Direction == "Receive" && payment.Status == "Posted" &&
                  payment.PaymentDate <= toDate
            select new CustomerStatementSource(
                payment.PaymentDate, 2, invoice.CurrencyCode, "Receipt", payment.PaymentNumber,
                payment.PaymentMethod ?? "Customer receipt", -allocation.Amount))
            .ToListAsync(cancellationToken));
        sources.AddRange(await (
            from note in db.SalesCreditNotes.AsNoTracking()
            join invoice in db.SalesInvoices.AsNoTracking()
                on new { note.TenantId, note.CompanyId, InvoiceId = note.SalesInvoiceId }
                equals new { invoice.TenantId, invoice.CompanyId, InvoiceId = invoice.Id }
            where note.CompanyId == companyId && invoice.CustomerId == customerId &&
                  note.Status == "Posted" && note.CreditNoteDate <= toDate
            select new CustomerStatementSource(
                note.CreditNoteDate, 1, invoice.CurrencyCode, "Credit note", note.CreditNoteNumber,
                note.Reason, -note.GrandTotal))
            .ToListAsync(cancellationToken));
        sources.AddRange(await (
            from refund in db.CustomerRefunds.AsNoTracking()
            join note in db.SalesCreditNotes.AsNoTracking()
                on new { refund.TenantId, refund.CompanyId, NoteId = refund.SalesCreditNoteId }
                equals new { note.TenantId, note.CompanyId, NoteId = note.Id }
            join invoice in db.SalesInvoices.AsNoTracking()
                on new { note.TenantId, note.CompanyId, InvoiceId = note.SalesInvoiceId }
                equals new { invoice.TenantId, invoice.CompanyId, InvoiceId = invoice.Id }
            where refund.CompanyId == companyId && invoice.CustomerId == customerId &&
                  refund.Status == "Posted" && note.Status == "Posted" &&
                  refund.RefundDate <= toDate
            select new CustomerStatementSource(
                refund.RefundDate, 3, invoice.CurrencyCode, "Refund", refund.RefundNumber,
                "Credit note refund", refund.Amount))
            .ToListAsync(cancellationToken));

        var currencies = sources.Where(item => item.Date <= toDate)
            .GroupBy(item => item.CurrencyCode)
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var opening = group.Where(item => item.Date < fromDate).Sum(item => item.Amount);
                var balance = opening;
                var transactions = new List<CustomerStatementTransactionDto>();
                foreach (var item in group
                             .Where(item => item.Date >= fromDate && item.Date <= toDate)
                             .OrderBy(item => item.Date)
                             .ThenBy(item => item.SortOrder)
                             .ThenBy(item => item.Reference))
                {
                    balance += item.Amount;
                    transactions.Add(new CustomerStatementTransactionDto(
                        item.Date,
                        item.TransactionType,
                        item.Reference,
                        item.Description,
                        item.Amount,
                        balance));
                }

                return new CustomerStatementCurrencyDto(group.Key, opening, transactions, balance);
            })
            .ToArray();

        return new CustomerStatementReportDto(
            companyId, customerId, customer.PartyNo, customer.DisplayName, fromDate, toDate, currencies);
    }

    public async Task<FixedAssetDepreciationReportDto?> GetFixedAssetDepreciationAsync(
        long companyId,
        DateOnly asOfDate,
        CancellationToken cancellationToken)
    {
        var currency = await GetCompanyCurrencyAsync(companyId, cancellationToken);
        if (currency is null) return null;

        var assets = await (
            from asset in db.FixedAssets.AsNoTracking()
            join acquisition in db.JournalEntries.AsNoTracking()
                on new { asset.TenantId, asset.CompanyId, EntryId = asset.AcquisitionJournalEntryId }
                equals new { acquisition.TenantId, acquisition.CompanyId, EntryId = acquisition.Id }
            where asset.CompanyId == companyId &&
                  asset.AcquisitionDate <= asOfDate &&
                  acquisition.Status == "Posted"
            orderby asset.AssetNumber
            select new
            {
                asset.Id,
                asset.AssetNumber,
                asset.Name,
                asset.AcquisitionDate,
                asset.InServiceDate,
                asset.DisposalDate,
                asset.Status,
                asset.AcquisitionCost,
                asset.ResidualValue
            }).ToListAsync(cancellationToken);
        var assetIds = assets.Select(asset => asset.Id).ToArray();
        var accumulatedAmounts = await (
            from depreciation in db.FixedAssetDepreciations.AsNoTracking()
            join entry in db.JournalEntries.AsNoTracking()
                on new { depreciation.TenantId, depreciation.CompanyId, EntryId = depreciation.JournalEntryId }
                equals new { entry.TenantId, entry.CompanyId, EntryId = entry.Id }
            where depreciation.CompanyId == companyId &&
                  assetIds.Contains(depreciation.FixedAssetId) &&
                  depreciation.DepreciationDate <= asOfDate &&
                  entry.Status == "Posted"
            group depreciation by depreciation.FixedAssetId into grouped
            select new { AssetId = grouped.Key, Amount = grouped.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.AssetId, item => item.Amount, cancellationToken);

        var rows = assets.Select(asset =>
        {
            var accumulated = accumulatedAmounts.GetValueOrDefault(asset.Id);
            var disposed = asset.DisposalDate.HasValue && asset.DisposalDate.Value <= asOfDate;
            return new FixedAssetDepreciationRowDto(
                asset.Id,
                asset.AssetNumber,
                asset.Name,
                asset.AcquisitionDate,
                asset.InServiceDate,
                asset.DisposalDate,
                disposed ? "Disposed" : asset.Status,
                asset.AcquisitionCost,
                asset.ResidualValue,
                accumulated,
                disposed ? 0 : Math.Max(asset.ResidualValue, asset.AcquisitionCost - accumulated));
        }).ToArray();

        return new FixedAssetDepreciationReportDto(
            companyId,
            currency,
            asOfDate,
            rows,
            rows.Sum(item => item.AcquisitionCost),
            rows.Sum(item => item.AccumulatedDepreciation),
            rows.Sum(item => item.NetBookValue));
    }

    private static void EnsureDateRange(DateOnly fromDate, DateOnly toDate)
    {
        if (fromDate > toDate)
            throw ReportValidation("dateRange", "The end date must be on or after the start date.");
    }

    private static ReportValidationException ReportValidation(string key, string message) =>
        new(new Dictionary<string, string[]> { [key] = [message] });

    private static IReadOnlyList<TaxComponentDto> GetTaxComponents(TaxLineSource source)
    {
        var components = JsonSerializer.Deserialize<TaxComponentDto[]>(source.TaxComponentsJson)
            ?? throw new InvalidOperationException("The saved tax component data is invalid.");
        if (components.Length > 0) return components;
        return source.TaxCodeId.HasValue
            ? [new TaxComponentDto(
                source.TaxCodeId.Value,
                source.TaxCodeId.Value.ToString(),
                "Tax",
                source.TaxRatePercent,
                source.TaxAmount)]
            : [];
    }

    private sealed record TaxLineSource(
        long? TaxCodeId,
        string TaxComponentsJson,
        decimal TaxRatePercent,
        decimal TaxAmount,
        string CurrencyCode,
        string TransactionType,
        string DocumentType,
        long DocumentId,
        decimal TaxableAmount);

    private sealed record TradingAnalysisSource(
        long PartyId,
        string PartyNumber,
        string PartyName,
        string CurrencyCode,
        int DocumentCount,
        int AdjustmentCount,
        decimal NetAmount,
        decimal TaxAmount,
        decimal TotalAmount);

    private sealed record CustomerStatementSource(
        DateOnly Date,
        int SortOrder,
        string CurrencyCode,
        string TransactionType,
        string Reference,
        string Description,
        decimal Amount);
}
