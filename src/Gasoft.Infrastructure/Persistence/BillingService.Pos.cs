using Gasoft.Application.Billing;
using Gasoft.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gasoft.Infrastructure.Persistence;

public sealed partial class BillingService
{
    public async Task<PosSaleQuoteDto> GetPosSaleQuoteAsync(
        long companyId,
        PosSaleQuoteRequest request,
        CancellationToken cancellationToken)
    {
        return (await CalculatePosSaleAsync(companyId, request, cancellationToken)).Quote;
    }

    private async Task<PosSaleCalculation> CalculatePosSaleAsync(
        long companyId,
        PosSaleQuoteRequest request,
        CancellationToken cancellationToken)
    {
        var company = await EnsureCompanyAsync(companyId, cancellationToken);
        if (request.Lines is null || request.Lines.Count is < 1 or > 100)
            throw Validation("lines", "A POS sale must contain 1–100 lines.");
        if (!string.Equals(
                request.CurrencyCode,
                company.FunctionalCurrencyCode,
                StringComparison.OrdinalIgnoreCase) ||
            request.ExchangeRate != 1)
            throw Validation("currencyCode", "POS sales must use the company's functional currency.");
        if (request.PointsToRedeem < 0)
            throw Validation("pointsToRedeem", "Points to redeem cannot be negative.");

        var party = await db.Parties.SingleOrDefaultAsync(
            item => item.Id == request.PartyId && item.IsCustomer,
            cancellationToken);
        if (party is null)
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
            line.UnitPrice)).ToArray();
        var originalLines = await BuildLinesAsync(
            companyId,
            request.SaleDate,
            request.CurrencyCode,
            originalRequests,
            true,
            cancellationToken);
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
            cancellationToken);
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
                cancellationToken);
            netTotal = invoiceLines.Sum(line => line.NetAmount);
            if (netTotal != expectedNetTotal)
                throw Validation("discountValue", "The discount cannot be represented for these item quantities.");
        }

        var taxTotal = invoiceLines.Sum(line => line.TaxAmount);
        var grandTotal = netTotal + taxTotal;
        if (grandTotal <= 0)
            throw Validation("discountValue", "The sale total must remain greater than zero.");

        var availablePoints = await GetLoyaltyPointBalanceAsync(
            companyId,
            request.PartyId,
            cancellationToken);
        if (request.PointsToRedeem > 0 && party.PartyNo == "WALK-IN")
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
        var pointsEarned = party.PartyNo == "WALK-IN"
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
            pointsEarned);
        return new PosSaleCalculation(quote, discountedRequests, party.PartyNo != "WALK-IN", pointsBalance);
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
        return Math.Max(0, earned - redeemed);
    }

    private static CreateDocumentLineRequest ToInvoiceLine(PosSaleLineRequest line) =>
        new(line.RevenueAccountId, line.TaxCodeId, line.Description, line.Quantity, line.UnitPrice);

    private sealed record PosSaleCalculation(
        PosSaleQuoteDto Quote,
        List<CreateDocumentLineRequest> InvoiceLines,
        bool IsLoyaltyCustomer,
        long PointsBalance);
}
