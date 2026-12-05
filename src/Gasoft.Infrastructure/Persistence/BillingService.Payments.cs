using Gasoft.Application.Abstractions;
using Gasoft.Application.Billing;
using Gasoft.Application.Common;
using Gasoft.Application.Inventory;
using Gasoft.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Gasoft.Infrastructure.Persistence;

public sealed partial class BillingService
{
    public async Task<PaymentDto> CreatePaymentAsync(
        long companyId,
        CreatePaymentRequest request,
        CancellationToken cancellationToken)
    {
        var tenantId = EnsureTenant();
        await EnsureCompanyAsync(companyId, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        var direction = Normalize(request.Direction);
        if (direction is not ("Receive" or "Pay"))
        {
            errors["direction"] = ["Direction must be Receive or Pay."];
        }

        var paymentNumber = Normalize(request.PaymentNumber).ToUpperInvariant();
        if (paymentNumber.Length is 0 or > 40)
        {
            errors["paymentNumber"] = ["Payment number is required and must be at most 40 characters."];
        }

        if (request.Amount <= 0 || request.Amount > MaximumAmount)
        {
            errors["amount"] = ["Payment amount must be positive and within the supported range."];
        }

        ValidateExchangeRate(errors, request.ExchangeRate);
        ThrowIfInvalid(errors);
        var partyExists = await db.Parties.AnyAsync(
            party => party.Id == request.PartyId &&
                     (direction == "Receive" ? party.IsCustomer : party.IsSupplier),
            cancellationToken);
        if (!partyExists)
        {
            throw Validation("partyId", direction == "Receive"
                ? "Choose a customer in this tenant."
                : "Choose a supplier in this tenant.");
        }

        var company = await EnsureCompanyAsync(companyId, cancellationToken);
        var currency = await GetCurrencyAsync(request.CurrencyCode, cancellationToken);
        ValidateFunctionalExchangeRate(currency.Code, company.FunctionalCurrencyCode, request.ExchangeRate);
        if (decimal.Round(request.Amount, currency.DecimalPlaces) != request.Amount)
        {
            throw Validation("amount", $"Currency {currency.Code} supports {currency.DecimalPlaces} decimal places.");
        }

        var payment = new Payment
        {
            TenantId = tenantId,
            CompanyId = companyId,
            PartyId = request.PartyId,
            PaymentNumber = paymentNumber,
            Direction = direction,
            PaymentDate = request.PaymentDate,
            CurrencyCode = currency.Code,
            ExchangeRate = request.ExchangeRate,
            Amount = request.Amount
        };
        db.Payments.Add(payment);
        await SaveAsync(cancellationToken);
        return ToDto(payment);
    }

    public Task<PosSaleDto> CheckoutPosSaleAsync(
        long companyId,
        CheckoutPosSaleRequest request,
        CancellationToken cancellationToken) =>
        CheckoutSaleAsync(companyId, request, cancellationToken, useSuppliedTaxCodes: false);

    public Task<PosSaleDto> CheckoutCommerceSaleAsync(
        long companyId,
        CheckoutPosSaleRequest request,
        CancellationToken cancellationToken) =>
        CheckoutSaleAsync(companyId, request, cancellationToken, useSuppliedTaxCodes: true);

    private async Task<PosSaleDto> CheckoutSaleAsync(
        long companyId,
        CheckoutPosSaleRequest request,
        CancellationToken cancellationToken,
        bool useSuppliedTaxCodes)
    {
        if (request.Lines is null || request.Lines.Count is < 1 or > 100)
            throw Validation("lines", "A POS sale must contain 1–100 lines.");
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"Parties\" WHERE \"TenantId\" = {EnsureTenant()} AND \"Id\" = {request.PartyId} FOR UPDATE",
                cancellationToken);
        }
        var company = await EnsureCompanyAsync(companyId, cancellationToken);
        var resolvedLines = useSuppliedTaxCodes
            ? request.Lines
            : await ResolveCanadianPosTaxCodesAsync(
                company,
                request.Lines,
                request.SaleDate,
                cancellationToken);
        request = request with { Lines = resolvedLines };
        if (IsCanadianCompany(company))
        {
            request = request with
            {
                TaxAccounts = await GetCanadianPosTaxAccountsAsync(companyId, resolvedLines, cancellationToken)
            };
        }
        var quoteRequest = new PosSaleQuoteRequest(
            request.PartyId,
            request.SaleDate,
            request.CurrencyCode,
            request.ExchangeRate,
            request.Lines,
            request.DiscountType,
            request.DiscountValue,
            request.PointsToRedeem,
            request.LoyaltyReservationOrderId);
        var calculation = await CalculatePosSaleAsync(
            companyId,
            quoteRequest,
            cancellationToken,
            resolveCanadianPosTaxCodes: !useSuppliedTaxCodes,
            taxCalculationEnabledOverride: useSuppliedTaxCodes
                ? request.TaxCalculationEnabledAtCheckout
                : null,
            loyaltyEnabledOverride: useSuppliedTaxCodes
                ? request.LoyaltyEnabledAtCheckout
                : null);
        var quote = request.ApplyLoyaltyRewards
            ? calculation.Quote
            : calculation.Quote with { AvailablePoints = 0, PointsEarned = 0 };
        var shippingRevenueAmount = request.ShippingRevenueAmount ?? 0m;
        if (shippingRevenueAmount < 0 || shippingRevenueAmount > quote.Subtotal)
            throw Validation("shippingRevenueAmount", "Shipping revenue must be between zero and the sale subtotal.");
        long? productRevenueAccountId = null;
        if (shippingRevenueAmount > 0)
        {
            if (request.ShippingRevenueAccountId is not > 0)
                throw Validation("shippingRevenueAccountId", "Configure a shipping revenue account before checkout.");
            var revenueAccountIds = request.Lines.Select(line => line.RevenueAccountId).Distinct().ToArray();
            if (revenueAccountIds.Length != 1 || revenueAccountIds[0] == request.ShippingRevenueAccountId)
                throw Validation("shippingRevenueAccountId", "Shipping revenue requires a separate product revenue account.");
            productRevenueAccountId = revenueAccountIds[0];
            await EnsureAccountAsync(
                companyId, request.ShippingRevenueAccountId.Value, "Revenue", cancellationToken);
        }
        var amountToCollect = ResolvePosAmountToCollect(request, quote, calculation.IsLoyaltyCustomer);
        var tenders = ResolvePosTenders(request, amountToCollect);
        if (tenders.Sum(tender => tender.Amount) != amountToCollect)
            throw Validation("tenders", "Payment amounts must equal the amount due now.");
        foreach (var tender in tenders)
        {
            if (tender.SettlementAccountId == request.ReceivableAccountId)
                throw Validation("tenders", "Choose settlement accounts different from the receivable account.");
            await EnsureAccountAsync(companyId, tender.SettlementAccountId, "Asset", cancellationToken);
        }
        if (request.PointsToRedeem > 0)
            await EnsureAccountAsync(companyId, request.LoyaltyLiabilityAccountId, "Liability", cancellationToken);
        if (quote.PointsEarned > 0)
        {
            await EnsureAccountAsync(companyId, request.LoyaltyLiabilityAccountId, "Liability", cancellationToken);
            await EnsureAccountAsync(companyId, request.LoyaltyExpenseAccountId, "Expense", cancellationToken);
        }

        var invoice = await CreateInvoiceAsync(
            companyId,
            new CreateInvoiceRequest(
                request.PartyId,
                request.InvoiceNumber,
                request.SaleDate,
                request.SaleDate,
                request.CurrencyCode,
                request.ExchangeRate,
                calculation.InvoiceLines),
            cancellationToken);
        var postedInvoice = await PostInvoiceAsync(
            companyId,
            invoice.Id,
            new PostSalesInvoiceRequest(
                request.JournalId,
                request.AccountingPeriodId,
                request.ReceivableAccountId,
                request.TaxAccounts),
            cancellationToken)
            ?? throw new KeyNotFoundException("The POS invoice could not be found for posting.");

        if (shippingRevenueAmount > 0)
        {
            var currencyDecimalPlaces = await GetCurrencyDecimalPlacesAsync(
                request.CurrencyCode, cancellationToken);
            var netShippingRevenue = decimal.Round(
                shippingRevenueAmount * quote.NetTotal / quote.Subtotal,
                currencyDecimalPlaces,
                MidpointRounding.AwayFromZero);
            if (netShippingRevenue > 0)
            {
                var tenantId = EnsureTenant();
                db.JournalEntries.Add(new JournalEntry
                {
                    TenantId = tenantId,
                    CompanyId = companyId,
                    JournalId = request.JournalId,
                    AccountingPeriodId = request.AccountingPeriodId,
                    EntryDate = request.SaleDate,
                    Description = $"POS shipping revenue · {postedInvoice.InvoiceNumber}",
                    Status = "Posted",
                    TotalDebit = netShippingRevenue,
                    TotalCredit = netShippingRevenue,
                    Lines =
                    [
                        new JournalLine
                        {
                            TenantId = tenantId,
                            CompanyId = companyId,
                            TransactionCurrencyCode = request.CurrencyCode,
                            AccountId = productRevenueAccountId!.Value,
                            Debit = netShippingRevenue,
                            FunctionalDebit = netShippingRevenue,
                            ExchangeRate = request.ExchangeRate,
                            Description = "Reclassify shipping from product revenue"
                        },
                        new JournalLine
                        {
                            TenantId = tenantId,
                            CompanyId = companyId,
                            TransactionCurrencyCode = request.CurrencyCode,
                            AccountId = request.ShippingRevenueAccountId!.Value,
                            Credit = netShippingRevenue,
                            FunctionalCredit = netShippingRevenue,
                            ExchangeRate = request.ExchangeRate,
                            Description = "Shipping and delivery revenue"
                        }
                    ]
                });
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        InstallmentSale? installmentPlan = null;
        long? downPaymentInstallmentId = null;
        if (request.InstallmentSale is { } installmentTerms)
        {
            var invoiceEntity = await db.SalesInvoices.SingleAsync(
                item => item.Id == postedInvoice.Id && item.CompanyId == companyId,
                cancellationToken);
            installmentPlan = await CreatePlanForInvoiceAsync(
                companyId,
                invoiceEntity,
                installmentTerms.DownPaymentAmount,
                installmentTerms.InstallmentCount,
                installmentTerms.Cadence,
                cancellationToken);
            downPaymentInstallmentId = installmentPlan.Installments
                .OrderBy(item => item.Sequence)
                .First()
                .Id;
        }

        var postedPayments = new List<PaymentDto>();
        var paymentNumber = 0;
        foreach (var tender in tenders)
        {
            paymentNumber++;
            postedPayments.Add(await CreateAndPostPosPaymentAsync(
                companyId,
                request,
                postedInvoice,
                $"{request.PaymentNumber}-{paymentNumber:00}",
                tender.Method,
                tender.ExternalReference,
                tender.Amount,
                tender.SettlementAccountId,
                installmentPlan?.Id,
                downPaymentInstallmentId,
                cancellationToken));
        }

        if (request.PointsToRedeem > 0)
        {
            paymentNumber++;
            postedPayments.Add(await CreateAndPostPosPaymentAsync(
                companyId,
                request,
                postedInvoice,
                $"{request.PaymentNumber}-{paymentNumber:00}",
                "Loyalty points",
                null,
                quote.PointsRedemptionAmount,
                request.LoyaltyLiabilityAccountId,
                installmentPlan?.Id,
                downPaymentInstallmentId,
                cancellationToken));
            db.LoyaltyPointTransactions.Add(new LoyaltyPointTransaction
            {
                TenantId = EnsureTenant(),
                CompanyId = companyId,
                PartyId = request.PartyId,
                SalesInvoiceId = postedInvoice.Id,
                Type = "Redeem",
                Points = request.PointsToRedeem,
                CurrencyAmount = quote.PointsRedemptionAmount,
                TransactionDate = request.SaleDate
            });
        }

        if (quote.PointsEarned > 0)
        {
            var earnedAmount = quote.PointsEarned / 100m;
            var tenantId = EnsureTenant();
            db.JournalEntries.Add(new JournalEntry
            {
                TenantId = tenantId,
                CompanyId = companyId,
                JournalId = request.JournalId,
                AccountingPeriodId = request.AccountingPeriodId,
                EntryDate = request.SaleDate,
                Description = $"POS loyalty points earned · {postedInvoice.InvoiceNumber}",
                Status = "Posted",
                TotalDebit = earnedAmount,
                TotalCredit = earnedAmount,
                Lines =
                [
                    new JournalLine
                    {
                        TenantId = tenantId,
                        CompanyId = companyId,
                        TransactionCurrencyCode = request.CurrencyCode,
                        AccountId = request.LoyaltyExpenseAccountId,
                        Debit = earnedAmount,
                        FunctionalDebit = earnedAmount,
                        ExchangeRate = request.ExchangeRate,
                        Description = "Loyalty rewards expense"
                    },
                    new JournalLine
                    {
                        TenantId = tenantId,
                        CompanyId = companyId,
                        TransactionCurrencyCode = request.CurrencyCode,
                        AccountId = request.LoyaltyLiabilityAccountId,
                        Credit = earnedAmount,
                        FunctionalCredit = earnedAmount,
                        ExchangeRate = request.ExchangeRate,
                        Description = "Loyalty points liability"
                    }
                ]
            });
            db.LoyaltyPointTransactions.Add(new LoyaltyPointTransaction
            {
                TenantId = tenantId,
                CompanyId = companyId,
                PartyId = request.PartyId,
                SalesInvoiceId = postedInvoice.Id,
                Type = "Earn",
                Points = quote.PointsEarned,
                CurrencyAmount = earnedAmount,
                TransactionDate = request.SaleDate
            });
        }
        if (installmentPlan is not null)
        {
            var invoiceEntity = await db.SalesInvoices.SingleAsync(
                item => item.Id == postedInvoice.Id && item.CompanyId == companyId,
                cancellationToken);
            if (SalesInvoiceBalance.AllocatableAmount(
                    invoiceEntity.GrandTotal,
                    invoiceEntity.AllocatedTotal,
                    invoiceEntity.CreditedTotal,
                    invoiceEntity.RefundedTotal) == 0)
                installmentPlan.Status = "Completed";
            installmentPlan.Revision++;
            installmentPlan.UpdatedAt = DateTimeOffset.UtcNow;
        }
        await db.SaveChangesAsync(cancellationToken);

        var movementNumber = 0;
        foreach (var lineGroup in request.Lines.GroupBy(line => line.ItemId))
        {
            movementNumber++;
            await inventory.IssueAsync(
                companyId,
                new IssueStockRequest(
                    $"POS-{invoice.Id}-{movementNumber}",
                    lineGroup.Key,
                    request.WarehouseId,
                    null,
                    request.JournalId,
                    request.AccountingPeriodId,
                    request.InventoryAccountId,
                    request.CostOfGoodsSoldAccountId,
                    request.SaleDate,
                    lineGroup.Sum(line => line.Quantity)),
                cancellationToken);
        }

        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
        return new PosSaleDto(
            postedInvoice,
            postedPayments.FirstOrDefault(),
            postedPayments,
            quote.DiscountAmount,
            quote.PointsRedeemed,
            quote.PointsRedemptionAmount,
            quote.PointsEarned,
            request.ApplyLoyaltyRewards ? calculation.PointsBalance : 0,
            installmentPlan?.Id);
    }

    private async Task<PaymentDto> CreateAndPostPosPaymentAsync(
        long companyId,
        CheckoutPosSaleRequest request,
        InvoiceDto invoice,
        string paymentNumber,
        string method,
        string? externalReference,
        decimal amount,
        long settlementAccountId,
        long? installmentSaleId,
        long? installmentId,
        CancellationToken cancellationToken)
    {
        var payment = await CreatePaymentAsync(
            companyId,
            new CreatePaymentRequest(
                request.PartyId,
                paymentNumber,
                "Receive",
                request.SaleDate,
                request.CurrencyCode,
                request.ExchangeRate,
                amount),
            cancellationToken);
        var paymentEntity = await db.Payments.SingleAsync(
            item => item.Id == payment.Id && item.CompanyId == companyId,
            cancellationToken);
        paymentEntity.PaymentMethod = method;
        paymentEntity.ExternalReference = externalReference;
        await db.SaveChangesAsync(cancellationToken);

        var allocate = installmentSaleId.HasValue
            ? AllocatePaymentInternalAsync(
                companyId,
                payment.Id,
                new AllocatePaymentRequest(amount, invoice.Id, null, installmentSaleId, installmentId),
                true,
                cancellationToken)
            : AllocatePaymentAsync(
                companyId,
                payment.Id,
                new AllocatePaymentRequest(amount, invoice.Id, null),
                cancellationToken);
        var allocatedPayment = await allocate
            ?? throw new KeyNotFoundException("The POS payment could not be found for allocation.");
        return await PostPaymentAsync(
            companyId,
            allocatedPayment.Id,
            new PostPaymentRequest(
                request.JournalId,
                request.AccountingPeriodId,
                settlementAccountId,
                request.ReceivableAccountId),
            cancellationToken)
            ?? throw new KeyNotFoundException("The POS payment could not be found for posting.");
    }

    private static decimal ResolvePosAmountToCollect(
        CheckoutPosSaleRequest request,
        PosSaleQuoteDto quote,
        bool isNamedCustomer)
    {
        if (request.InstallmentSale is not { } terms)
            return quote.AmountDue;
        if (!isNamedCustomer)
            throw Validation("installmentSale", "Installment sales require a named customer.");
        if (terms.DownPaymentAmount < quote.PointsRedemptionAmount)
            throw Validation("installmentSale.downPaymentAmount", "The down payment must cover any loyalty points redeemed at checkout.");
        return terms.DownPaymentAmount - quote.PointsRedemptionAmount;
    }

    private static IReadOnlyList<PosPaymentTenderRequest> ResolvePosTenders(
        CheckoutPosSaleRequest request,
        decimal amountToCollect)
    {
        if (request.Tenders is null)
            return amountToCollect == 0
                ? []
                : [new PosPaymentTenderRequest("Cash", amountToCollect, request.SettlementAccountId)];
        if (request.Tenders.Count > 5)
            throw Validation("tenders", "A POS sale can use at most five payment methods.");
        var allowedMethods = new HashSet<string>(
            ["Cash", "Card", "Bank transfer", "Mobile wallet", "Other"],
            StringComparer.OrdinalIgnoreCase);
        var normalized = request.Tenders.Select((tender, index) =>
        {
            var method = Normalize(tender.Method);
            if (!allowedMethods.Contains(method))
                throw Validation($"tenders[{index}].method", "Choose a supported payment method.");
            var externalReference = Normalize(tender.ExternalReference);
            if (externalReference.Length > 120)
                throw Validation($"tenders[{index}].externalReference", "Payment reference must be at most 120 characters.");
            if (tender.Amount <= 0)
                throw Validation($"tenders[{index}].amount", "Each payment amount must be greater than zero.");
            if (tender.SettlementAccountId <= 0)
                throw Validation($"tenders[{index}].settlementAccountId", "Choose a settlement account.");
            return tender with
            {
                Method = allowedMethods.Single(value => string.Equals(value, method, StringComparison.OrdinalIgnoreCase)),
                ExternalReference = externalReference.Length == 0 ? null : externalReference
            };
        }).ToArray();
        if (normalized.Select(tender => tender.Method).Distinct(StringComparer.OrdinalIgnoreCase).Count() != normalized.Length)
            throw Validation("tenders", "Use each payment method at most once.");
        if (amountToCollect > 0 && normalized.Length == 0)
            throw Validation("tenders", "Choose a payment method for the amount due.");
        return normalized;
    }

    public async Task<IReadOnlyList<PaymentDto>> GetPaymentsAsync(
        long companyId,
        CancellationToken cancellationToken)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        var payments = await db.Payments.AsNoTracking()
            .Where(payment => payment.CompanyId == companyId)
            .OrderByDescending(payment => payment.PaymentDate)
            .ThenByDescending(payment => payment.Id)
            .Take(500)
            .ToListAsync(cancellationToken);
        return payments.Select(ToDto).ToArray();
    }

    public async Task<PagedResultDto<PaymentDto>> GetPaymentsPageAsync(
        long companyId, int page, int pageSize, CancellationToken cancellationToken)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        var result = await PagedQuery.ToPageAsync(
            db.Payments.AsNoTracking()
                .Where(payment => payment.CompanyId == companyId)
                .OrderByDescending(payment => payment.PaymentDate)
                .ThenByDescending(payment => payment.Id),
            page,
            pageSize,
            payment => payment,
            cancellationToken);
        return new PagedResultDto<PaymentDto>(
            result.Items.Select(ToDto).ToArray(), result.Page, result.PageSize, result.TotalCount, result.TotalPages);
    }

    public async Task<PaymentDto?> GetPaymentAsync(
        long companyId,
        long paymentId,
        CancellationToken cancellationToken)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        var payment = await db.Payments.AsNoTracking().SingleOrDefaultAsync(
            item => item.CompanyId == companyId && item.Id == paymentId, cancellationToken);
        return payment is null ? null : ToDto(payment);
    }

    public async Task<PaymentDto?> UpdatePaymentAsync(
        long companyId,
        long paymentId,
        UpdatePaymentRequest request,
        CancellationToken cancellationToken)
    {
        var company = await EnsureCompanyAsync(companyId, cancellationToken);
        var payment = await db.Payments.SingleOrDefaultAsync(
            item => item.CompanyId == companyId && item.Id == paymentId, cancellationToken);
        if (payment is null) return null;
        EnsureDraft(payment.Status);
        if (payment.AllocatedAmount != 0 || payment.JournalEntryId is not null)
            throw new BillingConflictException("A payment with allocations or a journal entry cannot be edited.");

        var errors = new Dictionary<string, string[]>();
        var direction = Normalize(request.Direction);
        if (direction is not ("Receive" or "Pay"))
            errors["direction"] = ["Direction must be Receive or Pay."];
        var number = Normalize(request.PaymentNumber).ToUpperInvariant();
        if (number.Length is 0 or > 40)
            errors["paymentNumber"] = ["Payment number is required and must be at most 40 characters."];
        if (request.Amount <= 0 || request.Amount > MaximumAmount)
            errors["amount"] = ["Payment amount must be positive and within the supported range."];
        ValidateExchangeRate(errors, request.ExchangeRate);
        ThrowIfInvalid(errors);
        if (!await db.Parties.AnyAsync(
                party => party.Id == request.PartyId &&
                         (direction == "Receive" ? party.IsCustomer : party.IsSupplier),
                cancellationToken))
            throw Validation("partyId", direction == "Receive"
                ? "Choose a customer in this tenant."
                : "Choose a supplier in this tenant.");
        var currency = await GetCurrencyAsync(request.CurrencyCode, cancellationToken);
        ValidateFunctionalExchangeRate(currency.Code, company.FunctionalCurrencyCode, request.ExchangeRate);
        if (decimal.Round(request.Amount, currency.DecimalPlaces) != request.Amount)
            throw Validation("amount", $"Currency {currency.Code} supports {currency.DecimalPlaces} decimal places.");
        payment.PartyId = request.PartyId;
        payment.PaymentNumber = number;
        payment.Direction = direction;
        payment.PaymentDate = request.PaymentDate;
        payment.CurrencyCode = currency.Code;
        payment.ExchangeRate = request.ExchangeRate;
        payment.Amount = request.Amount;
        payment.Revision++;
        await SaveAsync(cancellationToken);
        return ToDto(payment);
    }

    public Task<PaymentDto?> AllocatePaymentAsync(
        long companyId,
        long paymentId,
        AllocatePaymentRequest request,
        CancellationToken cancellationToken) =>
        AllocatePaymentInternalAsync(companyId, paymentId, request, false, cancellationToken);

    private async Task<PaymentDto?> AllocatePaymentInternalAsync(
        long companyId,
        long paymentId,
        AllocatePaymentRequest request,
        bool installmentCollection,
        CancellationToken cancellationToken)
    {
        EnsureTenant();
        var hasInvoice = request.SalesInvoiceId.HasValue;
        var hasBill = request.PurchaseBillId.HasValue;
        var hasInstallmentSale = request.InstallmentSaleId.HasValue;
        var hasInstallment = request.InstallmentId.HasValue;
        if (hasInvoice == hasBill)
        {
            throw Validation("target", "Specify exactly one sales invoice or purchase bill.");
        }
        if (hasInstallmentSale != hasInstallment ||
            (hasInstallmentSale && (!hasInvoice || !installmentCollection)))
        {
            throw Validation("installmentId", "Installment allocations must be recorded through the installment collection workflow.");
        }

        if (request.Amount <= 0 || request.Amount > MaximumAmount)
        {
            throw Validation("amount", "Allocation amount must be positive and within the supported range.");
        }

        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var payment = await db.Payments.SingleOrDefaultAsync(
            item => item.Id == paymentId && item.CompanyId == companyId,
            cancellationToken);
        if (payment is null)
        {
            return null;
        }

        EnsureDraft(payment.Status);
        var paymentCurrency = await GetCurrencyAsync(payment.CurrencyCode, cancellationToken);
        if (decimal.Round(request.Amount, paymentCurrency.DecimalPlaces) != request.Amount)
        {
            throw Validation("amount", $"Currency {paymentCurrency.Code} supports {paymentCurrency.DecimalPlaces} decimal places.");
        }
        if (payment.Direction == "Receive" && !hasInvoice || payment.Direction == "Pay" && !hasBill)
        {
            throw Validation("target", "Payment direction does not match the selected document type.");
        }

        if (hasInvoice)
        {
            var invoice = await db.SalesInvoices.SingleOrDefaultAsync(
                item => item.Id == request.SalesInvoiceId && item.CompanyId == companyId,
                cancellationToken);
            if (invoice is null)
            {
                throw Validation("salesInvoiceId", "Invoice was not found in this company.");
            }

            if (invoice.Status != "Posted" || invoice.CustomerId != payment.PartyId ||
                invoice.CurrencyCode != payment.CurrencyCode)
            {
                throw Validation("salesInvoiceId", "Invoice must be posted and match this payment's customer and currency.");
            }

            var activePlan = await db.InstallmentSales.SingleOrDefaultAsync(
                item => item.SalesInvoiceId == invoice.Id && item.Status == "Active",
                cancellationToken);
            if (activePlan is not null && !hasInstallmentSale)
                throw Validation("salesInvoiceId", "Use the installment collection workflow for invoices with an active plan.");

            if (hasInstallmentSale)
            {
                if (activePlan is null ||
                    activePlan.Id != request.InstallmentSaleId ||
                    activePlan.CompanyId != companyId)
                    throw Validation("installmentSaleId", "The active installment plan does not belong to this invoice.");
                var installment = await db.Installments.SingleOrDefaultAsync(
                    item => item.Id == request.InstallmentId &&
                            item.InstallmentSaleId == activePlan.Id &&
                            item.SalesInvoiceId == invoice.Id &&
                            item.CompanyId == companyId,
                    cancellationToken);
                if (installment is null)
                    throw Validation("installmentId", "Choose an installment from this invoice's plan.");
                var paidAmounts = await GetPostedInstallmentPaidAmountsAsync(
                    [activePlan.Id],
                    cancellationToken);
                var installmentRemaining = installment.ScheduledAmount -
                    paidAmounts.GetValueOrDefault((activePlan.Id, installment.Id));
                if (request.Amount > installmentRemaining)
                    throw Validation("amount", "Allocation cannot exceed the selected installment's remaining amount.");
            }

            if (request.Amount > SalesInvoiceBalance.AllocatableAmount(
                    invoice.GrandTotal,
                    invoice.AllocatedTotal,
                    invoice.CreditedTotal,
                    invoice.RefundedTotal) ||
                request.Amount > payment.Amount - payment.AllocatedAmount)
            {
                throw Validation("amount", "Allocation cannot exceed the remaining invoice balance or payment amount.");
            }

            invoice.AllocatedTotal += request.Amount;
            invoice.Revision++;
        }
        else
        {
            var bill = await db.PurchaseBills.SingleOrDefaultAsync(
                item => item.Id == request.PurchaseBillId && item.CompanyId == companyId,
                cancellationToken);
            if (bill is null)
            {
                throw Validation("purchaseBillId", "Bill was not found in this company.");
            }

            if (bill.Status != "Posted" || bill.SupplierId != payment.PartyId ||
                bill.CurrencyCode != payment.CurrencyCode)
            {
                throw Validation("purchaseBillId", "Bill must be posted and match this payment's supplier and currency.");
            }

            if (request.Amount > bill.GrandTotal - bill.AllocatedTotal ||
                request.Amount > payment.Amount - payment.AllocatedAmount)
            {
                throw Validation("amount", "Allocation cannot exceed the remaining bill balance or payment amount.");
            }

            bill.AllocatedTotal += request.Amount;
            bill.Revision++;
        }

        payment.AllocatedAmount += request.Amount;
        payment.Revision++;
        db.PaymentAllocations.Add(new PaymentAllocation
        {
            TenantId = payment.TenantId,
            CompanyId = companyId,
            PaymentId = payment.Id,
            SalesInvoiceId = request.SalesInvoiceId,
            PurchaseBillId = request.PurchaseBillId,
            InstallmentSaleId = request.InstallmentSaleId,
            InstallmentId = request.InstallmentId,
            Amount = request.Amount
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new BillingConflictException("The payment or document was allocated concurrently. Reload and retry.");
        }

        return ToDto(payment);
    }

    public async Task<PaymentDto?> PostPaymentAsync(
        long companyId,
        long paymentId,
        PostPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var tenantId = EnsureTenant();
        var company = await EnsureCompanyAsync(companyId, cancellationToken);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var payment = await db.Payments.SingleOrDefaultAsync(
            item => item.Id == paymentId && item.CompanyId == companyId,
            cancellationToken);
        if (payment is null)
        {
            return null;
        }

        EnsureDraft(payment.Status);
        var period = await GetPostingPeriodAsync(companyId, request.AccountingPeriodId, payment.PaymentDate, cancellationToken);
        await EnsureJournalAsync(companyId, request.JournalId, cancellationToken);
        var loyaltyRedemption = payment.PaymentMethod == "Loyalty points";
        await EnsureAccountAsync(
            companyId,
            request.CashAccountId,
            loyaltyRedemption ? "Liability" : "Asset",
            cancellationToken);
        await EnsureAccountAsync(companyId, request.ControlAccountId,
            payment.Direction == "Receive" ? "Asset" : "Liability", cancellationToken);

        var amount = payment.Amount;
        var functionalAmount = ConvertToFunctional(
            amount,
            payment.ExchangeRate,
            await GetCurrencyDecimalPlacesAsync(company.FunctionalCurrencyCode, cancellationToken));
        if (functionalAmount <= 0)
        {
            throw Validation("amount", "Payment amount is too small to post in the company's functional currency.");
        }

        var isReceipt = payment.Direction == "Receive";
        var journalEntry = new JournalEntry
        {
            TenantId = tenantId,
            CompanyId = companyId,
            JournalId = request.JournalId,
            AccountingPeriodId = period.Id,
            EntryDate = payment.PaymentDate,
            Description = $"Payment {payment.PaymentNumber}",
            Status = "Posted",
            TotalDebit = functionalAmount,
            TotalCredit = functionalAmount,
            Lines =
            [
                new JournalLine
                {
                    TenantId = tenantId,
                    CompanyId = companyId,
                    TransactionCurrencyCode = payment.CurrencyCode,
                    AccountId = isReceipt ? request.CashAccountId : request.ControlAccountId,
                    Debit = isReceipt ? amount : 0,
                    Credit = isReceipt ? 0 : amount,
                    FunctionalDebit = isReceipt ? functionalAmount : 0,
                    FunctionalCredit = isReceipt ? 0 : functionalAmount,
                    ExchangeRate = payment.ExchangeRate,
                    Description = isReceipt
                        ? loyaltyRedemption ? "Loyalty points redeemed" : $"{payment.PaymentMethod ?? "Cash"} received"
                        : "Supplier balance settled"
                },
                new JournalLine
                {
                    TenantId = tenantId,
                    CompanyId = companyId,
                    TransactionCurrencyCode = payment.CurrencyCode,
                    AccountId = isReceipt ? request.ControlAccountId : request.CashAccountId,
                    Debit = isReceipt ? 0 : amount,
                    Credit = isReceipt ? amount : 0,
                    FunctionalDebit = isReceipt ? 0 : functionalAmount,
                    FunctionalCredit = isReceipt ? functionalAmount : 0,
                    ExchangeRate = payment.ExchangeRate,
                    Description = isReceipt
                        ? "Customer balance settled"
                        : $"{payment.PaymentMethod ?? "Cash"} paid"
                }
            ]
        };
        db.JournalEntries.Add(journalEntry);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            payment.JournalEntryId = journalEntry.Id;
            payment.Status = "Posted";
            payment.Revision++;
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new BillingConflictException("This payment was changed by another request. Reload it and try again.");
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            throw new BillingConflictException("This payment was posted concurrently. Reload it before retrying.");
        }

        return ToDto(payment);
    }
}
