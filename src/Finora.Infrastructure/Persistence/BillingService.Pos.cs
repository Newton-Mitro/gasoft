using Finora.Application.Billing;
using Finora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Finora.Infrastructure.Persistence;

public sealed partial class BillingService
{
    public async Task<PosSaleQuoteDto> GetPosSaleQuoteAsync(
        long companyId,
        PosSaleQuoteRequest request,
        CancellationToken cancellationToken)
    {
        if (!request.PartyId.HasValue)
            throw Validation("partyId", "Choose a customer in this tenant.");
        return (await CalculatePosSaleAsync(companyId, request, cancellationToken)).Quote;
    }

    public async Task<PosSaleQuoteDto> GetCommerceSaleQuoteAsync(
        long companyId,
        PosSaleQuoteRequest request,
        CancellationToken cancellationToken)
    {
        return (await CalculatePosSaleAsync(
            companyId,
            request,
            cancellationToken,
            resolveCanadianPosTaxCodes: false)).Quote;
    }

    private async Task<PosSaleCalculation> CalculatePosSaleAsync(
        long companyId,
        PosSaleQuoteRequest request,
        CancellationToken cancellationToken,
        bool resolveCanadianPosTaxCodes = true,
        bool? taxCalculationEnabledOverride = null,
        bool? loyaltyEnabledOverride = null)
    {
        if (request.Lines is null || request.Lines.Count is < 1 or > 100)
            throw Validation("lines", "A POS sale must contain 1–100 lines.");
        var company = await EnsureCompanyAsync(companyId, cancellationToken);
        var featureSettings = await db.CommerceStoreSettings.AsNoTracking()
            .Where(settings => settings.CompanyId == companyId)
            .Select(settings => new { settings.TaxCalculationEnabled, settings.LoyaltyEnabled })
            .SingleOrDefaultAsync(cancellationToken);
        var taxCalculationEnabled = taxCalculationEnabledOverride ?? featureSettings?.TaxCalculationEnabled ?? true;
        var loyaltyEnabled = loyaltyEnabledOverride ?? featureSettings?.LoyaltyEnabled ?? true;
        request = request with
        {
            Lines = resolveCanadianPosTaxCodes && taxCalculationEnabled
                ? await ResolveCanadianPosTaxCodesAsync(
                    company,
                    request.Lines,
                    request.SaleDate,
                    cancellationToken)
                : request.Lines
        };
        if (!string.Equals(
                request.CurrencyCode,
                company.FunctionalCurrencyCode,
                StringComparison.OrdinalIgnoreCase) ||
            request.ExchangeRate != 1)
            throw Validation("currencyCode", "POS sales must use the company's functional currency.");
        if (request.PointsToRedeem < 0)
            throw Validation("pointsToRedeem", "Points to redeem cannot be negative.");
        if (!loyaltyEnabled && request.PointsToRedeem > 0)
            throw Validation("pointsToRedeem", "Loyalty points are disabled for this company.");

        var party = request.PartyId.HasValue
            ? await db.Parties.SingleOrDefaultAsync(
                item => item.Id == request.PartyId && item.IsCustomer,
                cancellationToken)
            : null;
        if (request.PartyId.HasValue && party is null)
            throw Validation("partyId", "Choose a customer in this tenant.");

        var itemIds = request.Lines.Select(line => line.ItemId).Distinct().ToArray();
        var pricedItemIds = await db.CompanyItemPrices
            .Where(price =>
                price.CompanyId == companyId &&
                price.CurrencyCode == company.FunctionalCurrencyCode &&
                price.UnitSellingPrice.HasValue &&
                itemIds.Contains(price.ItemId))
            .Select(price => price.ItemId)
            .ToHashSetAsync(cancellationToken);
        if (pricedItemIds.Count != itemIds.Length)
            throw Validation(
                "lines",
                "Configure a selling price in the selected company's functional currency for every item before checkout.");

        var originalRequests = request.Lines.Select(line => new CreateDocumentLineRequest(
            line.RevenueAccountId,
            line.TaxCodeId,
            line.Description,
            line.Quantity,
            line.UnitPrice,
            line.TaxCodeIds)).ToArray();
        var originalLines = await BuildLinesAsync(
            companyId,
            request.SaleDate,
            request.CurrencyCode,
            originalRequests,
            true,
            cancellationToken,
            taxCalculationEnabledOverride: taxCalculationEnabled);
        var decimalPlaces = await GetCurrencyDecimalPlacesAsync(
            company.FunctionalCurrencyCode,
            cancellationToken);
        var subtotal = originalLines.Sum(line => line.NetAmount);
        var discountAmount = CalculatePosDiscount(
            request.DiscountType,
            request.DiscountValue,
            subtotal,
            decimalPlaces);
        var discountedRequests = ApplyPosDiscount(
            request.Lines,
            originalLines,
            discountAmount,
            subtotal,
            decimalPlaces);
        var invoiceLines = await BuildLinesAsync(
            companyId,
            request.SaleDate,
            request.CurrencyCode,
            discountedRequests,
            true,
            cancellationToken,
            taxCalculationEnabledOverride: taxCalculationEnabled);
        var netTotal = invoiceLines.Sum(line => line.NetAmount);
        var expectedNetTotal = subtotal - discountAmount;
        if (netTotal != expectedNetTotal)
        {
            var lastRequest = discountedRequests[^1];
            var lastLine = invoiceLines[^1];
            var adjustedUnitPrice = decimal.Round(
                (lastLine.NetAmount + expectedNetTotal - netTotal) / lastLine.Quantity,
                6,
                MidpointRounding.AwayFromZero);
            if (adjustedUnitPrice < 0)
                throw Validation("discountValue", "The discount cannot be represented for these item quantities.");
            discountedRequests[^1] = lastRequest with { UnitPrice = adjustedUnitPrice };
            invoiceLines = await BuildLinesAsync(
                companyId,
                request.SaleDate,
                request.CurrencyCode,
                discountedRequests,
                true,
                cancellationToken,
                taxCalculationEnabledOverride: taxCalculationEnabled);
            netTotal = invoiceLines.Sum(line => line.NetAmount);
            if (netTotal != expectedNetTotal)
                throw Validation("discountValue", "The discount cannot be represented for these item quantities.");
        }

        var taxTotal = invoiceLines.Sum(line => line.TaxAmount);
        var grandTotal = netTotal + taxTotal;
        if (grandTotal <= 0)
            throw Validation("discountValue", "The sale total must remain greater than zero.");

        var availablePoints = party is null || !loyaltyEnabled
            ? 0
            : await GetLoyaltyPointBalanceAsync(
                companyId, party.Id, request.LoyaltyReservationOrderId, cancellationToken);
        if (request.PointsToRedeem > 0 && (party is null || party.PartyNo == "WALK-IN"))
            throw Validation("pointsToRedeem", "Loyalty points are available only for named customers.");
        if (request.PointsToRedeem > availablePoints)
            throw Validation("pointsToRedeem", $"Only {availablePoints} points are available for this customer.");

        var pointsValue = decimal.Round(
            request.PointsToRedeem / 100m,
            decimalPlaces,
            MidpointRounding.AwayFromZero);
        if (request.PointsToRedeem > 0 && pointsValue <= 0)
            throw Validation("pointsToRedeem", "Redeem more points to reach the smallest supported currency amount.");
        if (pointsValue > grandTotal)
            throw Validation("pointsToRedeem", "Redeemed points cannot exceed the sale total.");

        var eligibleSalesAmount = Math.Max(0, netTotal - pointsValue);
        var pointsEarned = party is null || party.PartyNo == "WALK-IN" || !loyaltyEnabled
            ? 0
            : decimal.ToInt64(decimal.Floor(eligibleSalesAmount));
        var pointsBalance = availablePoints - request.PointsToRedeem + pointsEarned;
        var quote = new PosSaleQuoteDto(
            subtotal,
            discountAmount,
            netTotal,
            taxTotal,
            grandTotal,
            availablePoints,
            request.PointsToRedeem,
            pointsValue,
            grandTotal - pointsValue,
            pointsEarned,
            invoiceLines.SelectMany(line => line.TaxComponents)
                .GroupBy(component => new { component.TaxCodeId, component.Code, component.TaxType, component.RatePercent })
                .Select(group => group.First() with { Amount = group.Sum(component => component.Amount) })
                .ToArray());
        return new PosSaleCalculation(
            quote,
            discountedRequests,
            party is not null && party.PartyNo != "WALK-IN",
            pointsBalance);
    }

    private async Task<IReadOnlyList<PosSaleLineRequest>> ResolveCanadianPosTaxCodesAsync(
        Company company,
        IReadOnlyList<PosSaleLineRequest> lines,
        DateOnly saleDate,
        CancellationToken cancellationToken)
    {
        if (!IsCanadianCompany(company)) return lines;
        var regionCode = NormalizeCanadianRegion(company.CityRegion);
        if (regionCode is null)
            throw Validation("company", "Set the company's Canadian province or territory before processing POS sales.");

        var itemIds = lines.Select(line => line.ItemId).Distinct().ToArray();
        var categories = await db.Items
            .Where(item => item.TenantId == company.TenantId && itemIds.Contains(item.Id))
            .Select(item => new { item.Id, item.TaxCategoryId })
            .ToDictionaryAsync(item => item.Id, item => item.TaxCategoryId, cancellationToken);
        if (categories.Count != itemIds.Length)
            throw Validation("lines", "One or more POS items could not be found in this tenant.");

        var canadaId = 124L;
        var provinceId = await db.TaxJurisdictions
            .Where(jurisdiction => jurisdiction.CountryCode == "CA" && jurisdiction.RegionCode == regionCode)
            .Select(jurisdiction => jurisdiction.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (provinceId == 0)
            throw Validation("company", "The company's province or territory is not configured for Canadian tax.");

        var isHstProvince = regionCode is "NB" or "NL" or "NS" or "ON" or "PE";
        var hasProvincialTax = regionCode is "BC" or "MB" or "QC" or "SK";
        var registrationIds = await db.TenantTaxRegistrations
            .Where(registration => registration.CompanyId == company.Id)
            .Select(registration => registration.JurisdictionId)
            .ToArrayAsync(cancellationToken);
        var resolvedByCategory = new Dictionary<long, long[]>();
        foreach (var categoryId in categories.Values.Distinct())
        {
            if (categoryId == TaxCategorySeed.ExemptId)
            {
                resolvedByCategory[categoryId] = [];
                continue;
            }

            var jurisdictionIds = categoryId == TaxCategorySeed.ZeroRatedId
                ? new[] { canadaId }
                : isHstProvince
                    ? new[] { provinceId }
                    : hasProvincialTax ? new[] { canadaId, provinceId } : new[] { canadaId };
            if (jurisdictionIds.Any(id => !registrationIds.Contains(id)))
                throw Validation("taxAccounts", "Add the required Canadian tax registrations for the POS location.");

            var codes = await (
                from code in db.TaxCodes
                join rate in db.TaxRates on code.Id equals rate.TaxCodeId
                where code.CategoryId == categoryId &&
                      jurisdictionIds.Contains(code.JurisdictionId) &&
                      ((code.TenantId == null && code.CompanyId == null) ||
                       (code.TenantId == company.TenantId && code.CompanyId == company.Id)) &&
                      rate.ValidFrom <= saleDate &&
                      (rate.ValidTo == null || rate.ValidTo >= saleDate)
                select new
                {
                    code.Id,
                    code.Code,
                    code.JurisdictionId,
                    code.TenantId
                }).ToListAsync(cancellationToken);
            var selected = codes
                .GroupBy(code => (code.JurisdictionId, code.Code))
                .OrderBy(group => group.Key.JurisdictionId)
                .Select(group => group.Any(code => code.TenantId.HasValue)
                    ? group.Where(code => code.TenantId.HasValue).ToArray()
                    : group.ToArray())
                .ToArray();
            if (selected.Any(group => group.Length != 1) || selected.Length == 0)
                throw Validation("taxAccounts", "Configure exactly one effective tax code for each required POS tax component.");
            resolvedByCategory[categoryId] = selected.Select(group => group[0].Id).ToArray();
        }

        return lines.Select(line =>
        {
            var taxCodeIds = resolvedByCategory[categories[line.ItemId]];
            return line with
            {
                TaxCodeId = taxCodeIds.Length == 0 ? null : taxCodeIds[0],
                TaxCodeIds = taxCodeIds
            };
        }).ToArray();
    }

    private async Task<IReadOnlyList<TaxAccountMapping>> GetCanadianPosTaxAccountsAsync(
        long companyId,
        IReadOnlyList<PosSaleLineRequest> lines,
        CancellationToken cancellationToken)
    {
        var requiredIds = lines.SelectMany(line => line.TaxCodeIds ?? [])
            .Distinct()
            .ToHashSet();
        if (requiredIds.Count == 0) return [];

        var settings = await db.PosSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.CompanyId == companyId, cancellationToken)
            ?? throw Validation("taxAccounts", "Configure POS register settings before accepting taxable sales.");
        var mappings = JsonSerializer.Deserialize<TaxAccountMapping[]>(settings.TaxAccountsJson)
            ?? throw new InvalidOperationException("The saved POS tax account mappings are invalid.");
        if (settings.TaxCodeId.HasValue && settings.TaxAccountId.HasValue &&
            mappings.All(mapping => mapping.TaxCodeId != settings.TaxCodeId.Value))
        {
            mappings = [.. mappings, new TaxAccountMapping(settings.TaxCodeId.Value, settings.TaxAccountId.Value)];
        }
        var byCode = mappings.ToDictionary(mapping => mapping.TaxCodeId);
        if (requiredIds.Any(id => !byCode.ContainsKey(id)))
            throw Validation("taxAccounts", "Configure a liability account for every tax component used by the POS location.");
        return requiredIds.Select(id => byCode[id]).ToArray();
    }

    private static bool IsCanadianCompany(Company company) =>
        company.Country?.Trim().ToUpperInvariant() is "CA" or "CAN" or "CANADA";

    private static string? NormalizeCanadianRegion(string? region)
    {
        if (string.IsNullOrWhiteSpace(region)) return null;
        var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["AB"] = "AB", ["Alberta"] = "AB",
            ["BC"] = "BC", ["British Columbia"] = "BC",
            ["MB"] = "MB", ["Manitoba"] = "MB",
            ["NB"] = "NB", ["New Brunswick"] = "NB",
            ["NL"] = "NL", ["Newfoundland"] = "NL", ["Newfoundland and Labrador"] = "NL",
            ["NS"] = "NS", ["Nova Scotia"] = "NS",
            ["NT"] = "NT", ["Northwest Territories"] = "NT",
            ["NU"] = "NU", ["Nunavut"] = "NU",
            ["ON"] = "ON", ["Ontario"] = "ON",
            ["PE"] = "PE", ["PEI"] = "PE", ["Prince Edward Island"] = "PE",
            ["QC"] = "QC", ["Quebec"] = "QC",
            ["SK"] = "SK", ["Saskatchewan"] = "SK",
            ["YT"] = "YT", ["Yukon"] = "YT"
        };
        return region.Split([',', ';', '/', '|'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(part => aliases.TryGetValue(part, out var code) ? code : null)
            .LastOrDefault(code => code is not null);
    }

    private static decimal CalculatePosDiscount(
        string? discountType,
        decimal discountValue,
        decimal subtotal,
        int decimalPlaces)
    {
        var type = Normalize(discountType).ToLowerInvariant();
        if (type is "" or "none")
        {
            if (discountValue != 0)
                throw Validation("discountValue", "A discount type is required for a non-zero discount.");
            return 0;
        }

        if (discountValue <= 0)
            throw Validation("discountValue", "Enter a discount greater than zero.");

        var amount = type switch
        {
            "percentage" when discountValue < 100 =>
                decimal.Round(subtotal * discountValue / 100m, decimalPlaces, MidpointRounding.AwayFromZero),
            "percentage" => throw Validation("discountValue", "A percentage discount must be less than 100%."),
            "fixed" when discountValue < subtotal =>
                decimal.Round(discountValue, decimalPlaces, MidpointRounding.AwayFromZero),
            "fixed" => throw Validation("discountValue", "A fixed discount must be less than the sale subtotal."),
            _ => throw Validation("discountType", "Choose no discount, a percentage, or a fixed discount.")
        };
        if (amount <= 0 || amount >= subtotal)
            throw Validation("discountValue", "The discount must be less than the sale subtotal.");
        return amount;
    }

    private static List<CreateDocumentLineRequest> ApplyPosDiscount(
        IReadOnlyList<PosSaleLineRequest> requests,
        IReadOnlyList<CalculatedLine> calculated,
        decimal discountAmount,
        decimal subtotal,
        int decimalPlaces)
    {
        if (discountAmount == 0)
            return requests.Select(ToInvoiceLine).ToList();

        var remainingDiscount = discountAmount;
        var result = new List<CreateDocumentLineRequest>(requests.Count);
        for (var index = 0; index < requests.Count; index++)
        {
            var line = calculated[index];
            var allocation = index == requests.Count - 1
                ? remainingDiscount
                : decimal.Round(
                    discountAmount * line.NetAmount / subtotal,
                    decimalPlaces,
                    MidpointRounding.AwayFromZero);
            allocation = Math.Clamp(allocation, 0, line.NetAmount);
            remainingDiscount -= allocation;
            var targetNet = line.NetAmount - allocation;
            var unitPrice = decimal.Round(
                targetNet / line.Quantity,
                6,
                MidpointRounding.AwayFromZero);
            result.Add(ToInvoiceLine(requests[index]) with { UnitPrice = unitPrice });
        }

        return result;
    }

    private async Task<long> GetLoyaltyPointBalanceAsync(
        long companyId,
        long partyId,
        long? excludedReservationOrderId,
        CancellationToken cancellationToken)
    {
        var earned = await db.LoyaltyPointTransactions
            .Where(entry => entry.CompanyId == companyId &&
                            entry.PartyId == partyId &&
                            entry.Type == "Earn")
            .SumAsync(entry => (long?)entry.Points, cancellationToken) ?? 0;
        var redeemed = await db.LoyaltyPointTransactions
            .Where(entry => entry.CompanyId == companyId &&
                            entry.PartyId == partyId &&
                            entry.Type == "Redeem")
            .SumAsync(entry => (long?)entry.Points, cancellationToken) ?? 0;
        var reservations = await CommerceOrderLoyaltyReservations.GetReservedPointsByPartyAsync(
            db,
            EnsureTenant(),
            companyId,
            [partyId],
            cancellationToken,
            excludedReservationOrderId);
        return Math.Max(0, earned - redeemed - reservations.GetValueOrDefault(partyId));
    }

    private static CreateDocumentLineRequest ToInvoiceLine(PosSaleLineRequest line) =>
        new(line.RevenueAccountId, line.TaxCodeId, line.Description, line.Quantity, line.UnitPrice, line.TaxCodeIds);

    private sealed record PosSaleCalculation(
        PosSaleQuoteDto Quote,
        List<CreateDocumentLineRequest> InvoiceLines,
        bool IsLoyaltyCustomer,
        long PointsBalance);
}
