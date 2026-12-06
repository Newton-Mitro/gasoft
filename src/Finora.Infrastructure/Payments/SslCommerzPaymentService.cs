using System.Globalization;
using System.Net.Mail;
using System.Security.Claims;
using System.Text.Json;
using Finora.Application.Abstractions;
using Finora.Application.Billing;
using Finora.Application.Ecommerce;
using Finora.Application.Inventory;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure.Payments;

public sealed class SslCommerzPaymentService(
    AppDbContext db,
    IBillingService billing,
    ICurrentTenant currentTenant,
    IHttpContextAccessor httpContextAccessor,
    ISslCommerzGatewayClient gateway,
    IOptions<SslCommerzOptions> options) : ISslCommerzPaymentService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly SslCommerzOptions _options = options.Value;

    public async Task<StartSslCommerzPaymentDto> StartAsync(
        long companyId,
        StartSslCommerzPaymentRequest request,
        CancellationToken cancellationToken)
        => await StartAsync(companyId, request, null, cancellationToken);

    public async Task<StartSslCommerzPaymentDto> StartCommerceOrderAsync(
        long companyId,
        long orderId,
        StartSslCommerzPaymentRequest request,
        CancellationToken cancellationToken) =>
        await StartAsync(companyId, request, orderId, cancellationToken);

    private async Task<StartSslCommerzPaymentDto> StartAsync(
        long companyId,
        StartSslCommerzPaymentRequest request,
        long? commerceOrderId,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var tenantId = currentTenant.TenantId
            ?? throw new UnauthorizedAccessException("A tenant-scoped access token is required.");
        var userId = currentTenant.UserId ?? (commerceOrderId.HasValue
            ? 0
            : throw new UnauthorizedAccessException("A user-scoped access token is required."));
        decimal? commerceOrderGrandTotal = null;
        if (commerceOrderId.HasValue)
        {
            commerceOrderGrandTotal = await db.CommerceOrders
                .Where(
                item => item.Id == commerceOrderId.Value &&
                        item.CompanyId == companyId &&
                        item.Status == "PendingPayment")
                .Select(item => (decimal?)item.GrandTotal)
                .SingleOrDefaultAsync(cancellationToken);
            if (!commerceOrderGrandTotal.HasValue)
                throw new KeyNotFoundException("The commerce order is not awaiting online payment.");
        }
        var saleRequest = request.Sale
            ?? throw new SslCommerzPaymentValidationException(
                new Dictionary<string, string[]> { ["sale"] = ["A POS sale is required."] });
        var currencyCode = saleRequest.CurrencyCode?.Trim().ToUpperInvariant() ?? "";
        var errors = new Dictionary<string, string[]>();
        if (request.Customer is null)
            errors["customer"] = ["Customer billing details are required for SSLCOMMERZ checkout."];
        if (currencyCode != "BDT")
            errors["sale.currencyCode"] = ["SSLCOMMERZ checkout currently supports BDT sales only."];

        var party = await db.Parties.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.Id == saleRequest.PartyId && item.IsCustomer,
                cancellationToken)
            ?? throw new KeyNotFoundException("Choose a customer in this tenant.");

        var customer = ValidateCustomer(request.Customer ?? new("", "", "", "", "", ""), party, errors);
        var quoteRequest = new PosSaleQuoteRequest(
            saleRequest.PartyId,
            saleRequest.SaleDate,
            currencyCode,
            saleRequest.ExchangeRate,
            saleRequest.Lines,
            saleRequest.DiscountType,
            saleRequest.DiscountValue,
            saleRequest.PointsToRedeem,
            commerceOrderId);
        var quote = commerceOrderId.HasValue
            ? await billing.GetCommerceSaleQuoteAsync(companyId, quoteRequest, cancellationToken)
            : await billing.GetPosSaleQuoteAsync(companyId, quoteRequest, cancellationToken);
        if (commerceOrderGrandTotal.HasValue && quote.AmountDue != commerceOrderGrandTotal.Value)
            errors["sale"] = ["The checkout total changed. Refresh the quote before starting payment."];
        var amountToCollect = quote.AmountDue;
        if (saleRequest.InstallmentSale is { } installmentTerms)
        {
            if (party.PartyNo == "WALK-IN")
                errors["sale.installmentSale"] = ["Installment sales require a named customer."];
            if (installmentTerms.DownPaymentAmount < quote.PointsRedemptionAmount)
                errors["sale.installmentSale.downPaymentAmount"] =
                    ["The down payment must cover any loyalty points redeemed at checkout."];
            amountToCollect = Math.Max(0, installmentTerms.DownPaymentAmount - quote.PointsRedemptionAmount);
            try
            {
                var decimalPlaces = await db.Currencies
                    .Where(currency => currency.Code == currencyCode)
                    .Select(currency => (int)currency.DecimalPlaces)
                    .SingleAsync(cancellationToken);
                _ = InstallmentScheduleBuilder.Build(
                    quote.GrandTotal,
                    installmentTerms.DownPaymentAmount,
                    installmentTerms.InstallmentCount,
                    installmentTerms.Cadence,
                    saleRequest.SaleDate,
                    decimalPlaces);
            }
            catch (ArgumentException exception)
            {
                errors["sale.installmentSale"] = [exception.Message];
            }
        }
        if (amountToCollect is < 10 or > 500000)
            errors["sale.amountDue"] = ["SSLCOMMERZ supports payment amounts from BDT 10.00 to BDT 500,000.00."];
        if (decimal.Round(amountToCollect, 2) != amountToCollect)
            errors["sale.amountDue"] = ["SSLCOMMERZ supports amounts with up to two decimal places."];

        var settings = await db.PosSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.CompanyId == companyId, cancellationToken);
        var settlementAccountId = settings?.CardSettlementAccountId ?? settings?.SettlementAccountId;
        if (!settlementAccountId.HasValue)
            errors["settings.cardSettlementAccountId"] = ["Complete the POS card settlement account setup before using SSLCOMMERZ."];
        if (errors.Count != 0)
            throw new SslCommerzPaymentValidationException(errors);

        var transactionId = Guid.NewGuid().ToString("N")[..30].ToUpperInvariant();
        var checkoutRequest = saleRequest with
        {
            InvoiceNumber = $"POS-{transactionId}",
            PaymentNumber = $"SSL-{transactionId}",
            CurrencyCode = currencyCode,
            SettlementAccountId = settlementAccountId!.Value,
            Tenders = [new PosPaymentTenderRequest("Card", amountToCollect, settlementAccountId.Value)]
        };
        var now = DateTimeOffset.UtcNow;
        var payment = new PosGatewayPayment
        {
            TenantId = tenantId,
            CompanyId = companyId,
            EcommerceOrderId = commerceOrderId,
            UserId = userId,
            TransactionId = transactionId,
            GatewayProvider = "SslCommerz",
            Status = "Initiated",
            CurrencyCode = "BDT",
            Amount = amountToCollect,
            CheckoutRequestJson = JsonSerializer.Serialize(checkoutRequest, JsonOptions),
            CreatedAt = now,
            UpdatedAt = now
        };
        db.PosGatewayPayments.Add(payment);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            var gatewayUrl = await gateway.InitiateAsync(
                new SslCommerzInitiationRequest(
                    transactionId,
                    payment.Amount,
                    ProductName(saleRequest.Lines),
                    party.DisplayName,
                    customer,
                    CallbackUrl("success"),
                    CallbackUrl("fail"),
                    CallbackUrl("cancel")),
                cancellationToken);
            return new StartSslCommerzPaymentDto(transactionId, gatewayUrl);
        }
        catch (SslCommerzGatewayException)
        {
            payment.Status = "Failed";
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            throw;
        }
    }

    public async Task<SslCommerzCallbackResult> HandleCallbackAsync(
        string callbackKind,
        IReadOnlyDictionary<string, string?> form,
        CancellationToken cancellationToken)
    {
        var transactionId = FormValue(form, "tran_id");
        if (transactionId.Length == 0)
            return new SslCommerzCallbackResult("", "Unknown");

        var initial = await db.PosGatewayPayments.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.TransactionId == transactionId && item.GatewayProvider == "SslCommerz",
                cancellationToken);
        if (initial is null)
            return new SslCommerzCallbackResult(transactionId, "Unknown");
        if (initial.Status != "Initiated")
            return await CreateCallbackResultAsync(initial, initial.Status, callbackKind, cancellationToken);

        if (callbackKind == "ipn")
        {
            var providerStatus = FormValue(form, "status");
            if (providerStatus.Equals("FAILED", StringComparison.OrdinalIgnoreCase))
                return await SetTerminalStatusAsync(initial, "Failed", cancellationToken);
            if (IsCancellationStatus(providerStatus))
                return await SetTerminalStatusAsync(initial, "Cancelled", cancellationToken);
            if (!providerStatus.Equals("VALID", StringComparison.OrdinalIgnoreCase) &&
                !providerStatus.Equals("VALIDATED", StringComparison.OrdinalIgnoreCase))
                return new SslCommerzCallbackResult(transactionId, "Initiated");
        }
        else if (callbackKind == "fail")
        {
            return await SetTerminalStatusAsync(initial, "Failed", cancellationToken);
        }
        else if (callbackKind == "cancel")
        {
            return await SetTerminalStatusAsync(initial, "Cancelled", cancellationToken);
        }
        else if (callbackKind != "success")
        {
            throw new ArgumentOutOfRangeException(nameof(callbackKind), "Unsupported SSLCOMMERZ callback.");
        }

        var valueId = FormValue(form, "val_id");
        if (valueId.Length == 0)
            return new SslCommerzCallbackResult(transactionId, "Initiated");
        SslCommerzValidationResult validation;
        try
        {
            validation = await gateway.ValidateAsync(valueId, cancellationToken);
        }
        catch (SslCommerzGatewayException) when (initial.EcommerceOrderId.HasValue)
        {
            return await CreateCallbackResultAsync(initial, initial.Status, callbackKind, cancellationToken);
        }
        if (!IsProviderValidationApproved(validation))
            return await SetTerminalStatusAsync(initial, "Failed", cancellationToken);
        if (!MatchesPaymentIdentity(initial, validation, valueId))
            return await SetTerminalStatusAsync(
                initial,
                "RequiresReview",
                cancellationToken,
                validation.ValueId);
        if (!MatchesPaymentAmount(initial, validation) || validation.RiskLevel != 0)
            return await SetTerminalStatusAsync(
                initial,
                "RequiresReview",
                cancellationToken,
                validation.ValueId);

        if (initial.EcommerceOrderId.HasValue)
            return await CompleteCommercePaymentAsync(
                initial,
                validation.ValueId,
                callbackKind,
                cancellationToken);

        SetCallbackPrincipal(initial);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockPaymentAsync(initial.Id, cancellationToken);
        var payment = await db.PosGatewayPayments.SingleAsync(
            item => item.Id == initial.Id && item.TransactionId == transactionId,
            cancellationToken);
        if (payment.Status == "Completed")
        {
            await transaction.CommitAsync(cancellationToken);
            return new SslCommerzCallbackResult(transactionId, payment.Status);
        }
        if (payment.Status != "Initiated")
        {
            await transaction.CommitAsync(cancellationToken);
            return new SslCommerzCallbackResult(transactionId, payment.Status);
        }

        var checkoutRequest = JsonSerializer.Deserialize<CheckoutPosSaleRequest>(
            payment.CheckoutRequestJson,
            JsonOptions)
            ?? throw new InvalidOperationException("The saved POS checkout request is invalid.");
        PosSaleDto sale;
        try
        {
            sale = await billing.CheckoutPosSaleAsync(payment.CompanyId, checkoutRequest, cancellationToken);
        }
        catch (BillingValidationException)
        {
            return await RequireReviewAsync(initial, transaction, validation.ValueId, cancellationToken);
        }
        catch (BillingConflictException)
        {
            return await RequireReviewAsync(initial, transaction, validation.ValueId, cancellationToken);
        }
        catch (InventoryValidationException)
        {
            return await RequireReviewAsync(initial, transaction, validation.ValueId, cancellationToken);
        }
        catch (InventoryConflictException)
        {
            return await RequireReviewAsync(initial, transaction, validation.ValueId, cancellationToken);
        }
        catch (KeyNotFoundException)
        {
            return await RequireReviewAsync(initial, transaction, validation.ValueId, cancellationToken);
        }
        payment.Status = "Completed";
        payment.GatewayTransactionId = validation.ValueId;
        payment.SaleResultJson = JsonSerializer.Serialize(sale, JsonOptions);
        payment.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new SslCommerzCallbackResult(transactionId, payment.Status);
    }

    public async Task<SslCommerzPaymentStatusDto?> GetStatusAsync(
        long companyId,
        string transactionId,
        CancellationToken cancellationToken)
    {
        var payment = await db.PosGatewayPayments.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.CompanyId == companyId &&
                        item.TransactionId == transactionId &&
                        item.GatewayProvider == "SslCommerz",
                cancellationToken);
        if (payment is null)
            return null;

        var sale = payment.SaleResultJson is null
            ? null
            : JsonSerializer.Deserialize<PosSaleDto>(payment.SaleResultJson, JsonOptions);
        return new SslCommerzPaymentStatusDto(payment.Status, sale);
    }

    private async Task<SslCommerzCallbackResult> SetTerminalStatusAsync(
        PosGatewayPayment initial,
        string status,
        CancellationToken cancellationToken,
        string? gatewayTransactionId = null)
    {
        SetCallbackPrincipal(initial);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockPaymentAsync(initial.Id, cancellationToken);
        var payment = await db.PosGatewayPayments.SingleAsync(item => item.Id == initial.Id, cancellationToken);
        if (payment.Status == "Initiated")
        {
            payment.Status = status;
            payment.GatewayTransactionId = gatewayTransactionId;
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            if (payment.EcommerceOrderId.HasValue)
            {
                var order = await db.CommerceOrders.SingleAsync(
                    item => item.Id == payment.EcommerceOrderId.Value &&
                            item.CompanyId == payment.CompanyId,
                    cancellationToken);
                order.Status = status switch
                {
                    "Cancelled" => "PaymentCancelled",
                    "RequiresReview" => "PaymentReview",
                    _ => "PaymentFailed"
                };
                order.PaymentStatus = status switch
                {
                    "Cancelled" => "Cancelled",
                    "RequiresReview" => "Review",
                    _ => "Failed"
                };
                order.UpdatedAt = DateTimeOffset.UtcNow;
            }
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return await CreateCallbackResultAsync(payment, payment.Status, "success", cancellationToken);
    }

    private async Task<SslCommerzCallbackResult> RequireReviewAsync(
        PosGatewayPayment initial,
        IDbContextTransaction transaction,
        string gatewayTransactionId,
        CancellationToken cancellationToken)
    {
        await transaction.RollbackAsync(cancellationToken);
        await transaction.DisposeAsync();
        db.ChangeTracker.Clear();
        await using var reviewTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockPaymentAsync(initial.Id, cancellationToken);
        var payment = await db.PosGatewayPayments.SingleAsync(item => item.Id == initial.Id, cancellationToken);
        if (payment.Status == "Initiated")
        {
            payment.Status = "RequiresReview";
            payment.GatewayTransactionId = gatewayTransactionId;
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            if (payment.EcommerceOrderId.HasValue)
            {
                var order = await db.CommerceOrders.SingleAsync(
                    item => item.Id == payment.EcommerceOrderId.Value &&
                            item.CompanyId == payment.CompanyId,
                    cancellationToken);
                order.Status = "PaymentReview";
                order.PaymentStatus = "Review";
                order.UpdatedAt = DateTimeOffset.UtcNow;
            }
            await db.SaveChangesAsync(cancellationToken);
        }
        await reviewTransaction.CommitAsync(cancellationToken);
        return await CreateCallbackResultAsync(payment, payment.Status, "success", cancellationToken);
    }

    private async Task<SslCommerzCallbackResult> CompleteCommercePaymentAsync(
        PosGatewayPayment initial,
        string gatewayTransactionId,
        string callbackKind,
        CancellationToken cancellationToken)
    {
        SetCallbackPrincipal(initial);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockPaymentAsync(initial.Id, cancellationToken);
        var payment = await db.PosGatewayPayments.SingleAsync(
            item => item.Id == initial.Id && item.TransactionId == initial.TransactionId,
            cancellationToken);
        if (payment.Status == "Initiated")
        {
            var order = await db.CommerceOrders.SingleAsync(
                item => item.Id == payment.EcommerceOrderId &&
                        item.CompanyId == payment.CompanyId,
                cancellationToken);
            if (order.Status != "PendingPayment" || order.PaymentStatus != "Initiated")
            {
                payment.Status = "RequiresReview";
                order.Status = "PaymentReview";
                order.PaymentStatus = "Review";
            }
            else
            {
                payment.Status = "Completed";
                order.Status = "Confirmed";
                order.PaymentStatus = "Paid";
            }
            payment.GatewayTransactionId = gatewayTransactionId;
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            order.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return await CreateCallbackResultAsync(payment, payment.Status, callbackKind, cancellationToken);
    }

    private async Task<SslCommerzCallbackResult> CreateCallbackResultAsync(
        PosGatewayPayment payment,
        string status,
        string callbackKind,
        CancellationToken cancellationToken)
    {
        if (!payment.EcommerceOrderId.HasValue || callbackKind == "ipn")
            return new SslCommerzCallbackResult(payment.TransactionId, status);
        var order = await db.CommerceOrders.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.Id == payment.EcommerceOrderId.Value &&
                        item.TenantId == payment.TenantId &&
                        item.CompanyId == payment.CompanyId,
                cancellationToken);
        if (order is null)
            return new SslCommerzCallbackResult(payment.TransactionId, status);
        var baseUrl = _options.CommerceReturnUrl.TrimEnd('/');
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var returnUri) ||
            returnUri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException("Configure Payments:SSLCOMMERZ:CommerceReturnUrl as an HTTP or HTTPS origin.");
        var url = $"{baseUrl}/shop/{Uri.EscapeDataString(order.StoreSlug)}/order/{Uri.EscapeDataString(order.OrderNumber)}?payment={Uri.EscapeDataString(status)}";
        return new SslCommerzCallbackResult(payment.TransactionId, status, url);
    }

    private async Task LockPaymentAsync(long paymentId, CancellationToken cancellationToken)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"PosGatewayPayments\" WHERE \"Id\" = {paymentId} FOR UPDATE",
                cancellationToken);
        }
    }

    private void SetCallbackPrincipal(PosGatewayPayment payment)
    {
        var context = httpContextAccessor.HttpContext
            ?? throw new InvalidOperationException("An HTTP context is required to process an SSLCOMMERZ callback.");
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("tenant_id", payment.TenantId.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.NameIdentifier, payment.UserId.ToString(CultureInfo.InvariantCulture))
        ], "SSLCOMMERZ"));
    }

    private static bool IsProviderValidationApproved(SslCommerzValidationResult validation) =>
        validation.Status.Equals("VALID", StringComparison.OrdinalIgnoreCase) ||
        validation.Status.Equals("VALIDATED", StringComparison.OrdinalIgnoreCase);

    private static bool MatchesPaymentIdentity(
        PosGatewayPayment payment,
        SslCommerzValidationResult validation,
        string valueId) =>
        string.Equals(validation.TransactionId, payment.TransactionId, StringComparison.Ordinal) &&
        string.Equals(validation.ValueId, valueId, StringComparison.Ordinal);

    private static bool MatchesPaymentAmount(
        PosGatewayPayment payment,
        SslCommerzValidationResult validation)
    {
        return
            decimal.TryParse(validation.Amount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) &&
            amount == payment.Amount &&
            string.Equals(validation.Currency, payment.CurrencyCode, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(validation.CurrencyType, payment.CurrencyCode, StringComparison.OrdinalIgnoreCase) &&
            decimal.TryParse(validation.CurrencyAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var currencyAmount) &&
            currencyAmount == payment.Amount;
    }

    private static bool IsCancellationStatus(string status) =>
        status.Equals("CANCEL", StringComparison.OrdinalIgnoreCase) ||
        status.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase) ||
        status.Equals("CANCELED", StringComparison.OrdinalIgnoreCase);

    private SslCommerzCustomerDetails ValidateCustomer(
        SslCommerzCustomerDetails customer,
        Party party,
        Dictionary<string, string[]> errors)
    {
        var email = Required(customer.Email, party.Email, "customer.email", 50, errors);
        if (email.Length > 0 && !MailAddress.TryCreate(email, out _))
            errors["customer.email"] = ["Enter a valid customer email address."];
        return new SslCommerzCustomerDetails(
            email,
            Required(customer.Phone, party.Phone, "customer.phone", 20, errors),
            Required(customer.AddressLine1, null, "customer.addressLine1", 50, errors),
            Required(customer.City, null, "customer.city", 50, errors),
            Required(customer.PostalCode, null, "customer.postalCode", 30, errors),
            Required(customer.Country, null, "customer.country", 50, errors));
    }

    private static string Required(
        string? value,
        string? fallback,
        string field,
        int maxLength,
        Dictionary<string, string[]> errors)
    {
        var normalized = string.IsNullOrWhiteSpace(value) ? fallback?.Trim() ?? "" : value.Trim();
        if (normalized.Length == 0 || normalized.Length > maxLength)
            errors[field] = [$"Enter a value between 1 and {maxLength} characters."];
        return normalized;
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(_options.StoreId) ||
            string.IsNullOrWhiteSpace(_options.StorePassword))
            throw new SslCommerzGatewayUnavailableException(
                "SSLCOMMERZ is not configured. Add server-side store credentials to enable online payments.");
        if (!Uri.TryCreate(_options.CallbackBaseUrl, UriKind.Absolute, out var callbackUri) ||
            callbackUri.Scheme != Uri.UriSchemeHttps ||
            callbackUri.AbsolutePath != "/" ||
            callbackUri.Query.Length != 0 ||
            callbackUri.Fragment.Length != 0)
            throw new SslCommerzGatewayUnavailableException(
                "Configure Payments:SSLCOMMERZ:CallbackBaseUrl as the public HTTPS API origin.");
        if (!Uri.TryCreate(_options.PosReturnUrl, UriKind.Absolute, out var returnUri) ||
            returnUri.Scheme != Uri.UriSchemeHttps && returnUri.Scheme != Uri.UriSchemeHttp)
            throw new SslCommerzGatewayUnavailableException(
                "Configure App:PosUrl as the POS application origin.");
    }

    private string CallbackUrl(string callbackKind) =>
        $"{_options.CallbackBaseUrl.TrimEnd('/')}/api/v1/payments/sslcommerz/{callbackKind}";

    private static string ProductName(IReadOnlyList<PosSaleLineRequest> lines)
    {
        var productName = string.Join(", ", lines.Select(line => line.Description.Trim()).Distinct());
        return productName.Length == 0 ? "POS sale" : productName;
    }

    private static string FormValue(IReadOnlyDictionary<string, string?> form, string name) =>
        form.TryGetValue(name, out var value) ? value?.Trim() ?? "" : "";
}

public sealed class SslCommerzPaymentValidationException(
    IReadOnlyDictionary<string, string[]> errors)
    : Exception("The SSLCOMMERZ payment request is invalid.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}
