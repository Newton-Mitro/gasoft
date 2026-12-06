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
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure.Payments;

public sealed class StripePaymentService(
    AppDbContext db,
    IBillingService billing,
    ICurrentTenant currentTenant,
    IHttpContextAccessor httpContextAccessor,
    IStripeCheckoutGatewayClient gateway,
    IOptions<StripeOptions> options,
    ILogger<StripePaymentService> logger) : IStripePaymentService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly StripeOptions _options = options.Value;

    public Task<StartStripePaymentDto> StartAsync(
        long companyId,
        StartStripePaymentRequest request,
        CancellationToken cancellationToken) =>
        StartAsync(companyId, request, null, cancellationToken);

    public Task<StartStripePaymentDto> StartCommerceOrderAsync(
        long companyId,
        long orderId,
        StartStripePaymentRequest request,
        CancellationToken cancellationToken) =>
        StartAsync(companyId, request, orderId, cancellationToken);

    private async Task<StartStripePaymentDto> StartAsync(
        long companyId,
        StartStripePaymentRequest request,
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
                        item.Status == "PendingPayment" &&
                        item.PaymentMethod == "Stripe")
                .Select(item => (decimal?)item.GrandTotal)
                .SingleOrDefaultAsync(cancellationToken);
            if (!commerceOrderGrandTotal.HasValue)
                throw new KeyNotFoundException("The commerce order is not awaiting Stripe payment.");
        }

        var saleRequest = request.Sale
            ?? throw new StripePaymentValidationException(
                new Dictionary<string, string[]> { ["sale"] = ["A POS sale is required."] });
        var currencyCode = saleRequest.CurrencyCode?.Trim().ToUpperInvariant() ?? "";
        var errors = new Dictionary<string, string[]>();
        if (currencyCode.Length != 3 || currencyCode.Any(character => !char.IsAsciiLetter(character)))
            errors["sale.currencyCode"] = ["Enter a valid three-letter currency code."];
        if (!string.IsNullOrWhiteSpace(request.CustomerEmail) && !IsEmail(request.CustomerEmail))
            errors["customerEmail"] = ["Enter a valid customer email address."];

        var party = await db.Parties.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == saleRequest.PartyId && item.IsCustomer, cancellationToken)
            ?? throw new KeyNotFoundException("Choose a customer in this tenant.");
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

        var stripeAmount = request.StripeAmount;
        var manualTenders = saleRequest.Tenders ?? [];
        var allowedManualMethods = new HashSet<string>(
            ["Cash", "Bank transfer", "Mobile wallet", "Other"],
            StringComparer.OrdinalIgnoreCase);
        if (stripeAmount <= 0)
            errors["stripeAmount"] = ["The Stripe amount must be greater than zero."];
        if (manualTenders.Count > 4)
            errors["sale.tenders"] = ["Stripe can be combined with at most four other payment methods."];
        if (manualTenders.Any(tender =>
                string.IsNullOrWhiteSpace(tender.Method) ||
                !allowedManualMethods.Contains(tender.Method)))
            errors["sale.tenders"] = ["Use cash, bank transfer, mobile wallet, or other for the non-Stripe portion."];
        if (manualTenders.Any(tender => tender.Amount <= 0 || tender.SettlementAccountId <= 0))
            errors["sale.tenders"] = ["Each non-Stripe tender needs a positive amount and settlement account."];
        if (manualTenders.Select(tender => tender.Method).Distinct(StringComparer.OrdinalIgnoreCase).Count() != manualTenders.Count)
            errors["sale.tenders"] = ["Use each non-Stripe payment method at most once."];
        if (manualTenders.Sum(tender => tender.Amount) + stripeAmount != amountToCollect)
            errors["sale.tenders"] = ["The Stripe amount plus the other tender amounts must equal the amount due."];

        var currency = await db.Currencies.AsNoTracking()
            .Where(item => item.Code == currencyCode)
            .Select(item => new { item.DecimalPlaces })
            .SingleOrDefaultAsync(cancellationToken);
        if (currency is null)
            errors["sale.currencyCode"] = ["The selected currency is not supported."];
        if (amountToCollect <= 0)
            errors["sale.amountDue"] = ["The amount due must be greater than zero for Stripe checkout."];

        long amountMinor = 0;
        if (currency is not null)
        {
            try
            {
                amountMinor = ToMinorUnits(stripeAmount, currency.DecimalPlaces);
            }
            catch (ArgumentOutOfRangeException)
            {
                errors["stripeAmount"] = ["The Stripe amount exceeds Stripe's supported amount range."];
            }
            catch (ArgumentException)
            {
                errors["stripeAmount"] = ["The Stripe amount cannot have more decimal places than the currency supports."];
            }
        }

        var settings = await db.PosSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.CompanyId == companyId, cancellationToken);
        var settlementAccountId = settings?.CardSettlementAccountId ?? settings?.SettlementAccountId;
        if (!settlementAccountId.HasValue)
            errors["settings.cardSettlementAccountId"] =
                ["Complete the POS card settlement account setup before using Stripe."];
        if (errors.Count != 0)
            throw new StripePaymentValidationException(errors);

        var transactionId = Guid.NewGuid().ToString("N")[..30].ToUpperInvariant();
        var checkoutRequest = saleRequest with
        {
            InvoiceNumber = $"POS-{transactionId}",
            PaymentNumber = $"STR-{transactionId}",
            CurrencyCode = currencyCode,
            SettlementAccountId = settlementAccountId!.Value,
            Tenders =
            [
                .. manualTenders,
                new PosPaymentTenderRequest("Card", stripeAmount, settlementAccountId.Value)
            ]
        };
        var now = DateTimeOffset.UtcNow;
        var payment = new PosGatewayPayment
        {
            TenantId = tenantId,
            CompanyId = companyId,
            EcommerceOrderId = commerceOrderId,
            UserId = userId,
            TransactionId = transactionId,
            GatewayProvider = "Stripe",
            Status = "Initiated",
            CurrencyCode = currencyCode,
            Amount = stripeAmount,
            CheckoutRequestJson = JsonSerializer.Serialize(checkoutRequest, JsonOptions),
            CreatedAt = now,
            UpdatedAt = now
        };
        db.PosGatewayPayments.Add(payment);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            var session = await gateway.CreateSessionAsync(
                new StripeCheckoutSessionRequest(
                    transactionId,
                    currencyCode,
                    amountMinor,
                    ProductName(saleRequest.Lines),
                    request.CustomerEmail,
                    ApiReturnUrl("return", transactionId),
                    ApiReturnUrl("cancel", transactionId)),
                cancellationToken);
            if (string.IsNullOrWhiteSpace(session.Url))
                throw new StripeGatewayException("Stripe did not return a checkout URL.");
            payment.GatewayTransactionId = session.Id;
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return new StartStripePaymentDto(transactionId, session.Url);
        }
        catch (StripeGatewayException)
        {
            payment.Status = "Failed";
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            throw;
        }
    }

    public async Task<StripePaymentStatusDto?> GetStatusAsync(
        long companyId,
        string transactionId,
        CancellationToken cancellationToken)
    {
        var payment = await db.PosGatewayPayments.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.CompanyId == companyId &&
                        item.TransactionId == transactionId &&
                        item.GatewayProvider == "Stripe",
                cancellationToken);
        if (payment is null) return null;

        var sale = payment.SaleResultJson is null
            ? null
            : JsonSerializer.Deserialize<PosSaleDto>(payment.SaleResultJson, JsonOptions);
        return new StripePaymentStatusDto(payment.Status, sale);
    }

    public async Task HandleWebhookAsync(
        string payload,
        string signature,
        CancellationToken cancellationToken)
    {
        if (!StripeWebhookSignatureVerifier.IsValid(payload, signature, _options.WebhookSecret))
            throw new StripeWebhookSignatureException();

        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        var eventType = ReadString(root, "type");
        if (eventType is not (
                "checkout.session.completed" or
                "checkout.session.async_payment_succeeded" or
                "checkout.session.async_payment_failed" or
                "checkout.session.expired"))
            return;

        if (!root.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("object", out var sessionData) ||
            sessionData.ValueKind != JsonValueKind.Object)
            return;

        var session = StripeCheckoutGatewayClient.ParseSession(sessionData);
        if (!session.Metadata.TryGetValue("transaction_id", out var transactionId) ||
            string.IsNullOrWhiteSpace(transactionId))
            return;

        var initial = await FindPaymentAsync(transactionId, cancellationToken);
        if (initial is null) return;
        if (initial.Status != "Initiated") return;
        if (!await SessionMatchesPaymentAsync(initial, session, cancellationToken))
        {
            await SetTerminalStatusAsync(initial, "RequiresReview", session.Id, cancellationToken);
            return;
        }

        if (eventType == "checkout.session.expired" || session.Status == "expired")
        {
            await SetTerminalStatusAsync(initial, "Cancelled", session.Id, cancellationToken);
            return;
        }
        if (eventType == "checkout.session.async_payment_failed")
        {
            await SetTerminalStatusAsync(initial, "Failed", session.Id, cancellationToken);
            return;
        }
        if (session.PaymentStatus == "paid" && session.Status == "complete")
            await CompleteVerifiedPaymentAsync(initial, session, cancellationToken);
    }

    public async Task<StripePaymentReturnResult> HandleReturnAsync(
        string transactionId,
        string? sessionId,
        bool cancelled,
        CancellationToken cancellationToken)
    {
        var initial = await FindPaymentAsync(transactionId, cancellationToken)
            ?? throw new KeyNotFoundException("The Stripe payment transaction was not found.");

        if (initial.Status == "Initiated" && !string.IsNullOrWhiteSpace(initial.GatewayTransactionId))
        {
            try
            {
                var session = await gateway.GetSessionAsync(initial.GatewayTransactionId, cancellationToken);
                if (!await SessionMatchesPaymentAsync(initial, session, cancellationToken))
                {
                    await SetTerminalStatusAsync(initial, "RequiresReview", session.Id, cancellationToken);
                }
                else if (session.PaymentStatus == "paid" && session.Status == "complete")
                {
                    await CompleteVerifiedPaymentAsync(initial, session, cancellationToken);
                }
                else if (cancelled && session.Status == "open")
                {
                    var expiredSession = await gateway.ExpireSessionAsync(session.Id, cancellationToken);
                    if (expiredSession.Status == "expired")
                        await SetTerminalStatusAsync(initial, "Cancelled", expiredSession.Id, cancellationToken);
                    else if (expiredSession.PaymentStatus == "paid" && expiredSession.Status == "complete")
                        await CompleteVerifiedPaymentAsync(initial, expiredSession, cancellationToken);
                }
                else if (cancelled && session.Status == "expired")
                {
                    await SetTerminalStatusAsync(initial, "Cancelled", session.Id, cancellationToken);
                }
                else if (!cancelled &&
                         !string.IsNullOrWhiteSpace(sessionId) &&
                         !string.Equals(sessionId, initial.GatewayTransactionId, StringComparison.Ordinal))
                {
                    logger.LogWarning(
                        "Stripe return session did not match transaction {TransactionId}.",
                        transactionId);
                }
            }
            catch (StripeGatewayException exception)
            {
                logger.LogWarning(
                    exception,
                    "Could not verify the Stripe return for transaction {TransactionId}; waiting for the webhook.",
                    transactionId);
            }
        }

        var payment = await FindPaymentAsync(transactionId, cancellationToken) ?? initial;
        return new StripePaymentReturnResult(await BuildReturnUrlAsync(payment, cancellationToken));
    }

    private async Task CompleteVerifiedPaymentAsync(
        PosGatewayPayment initial,
        StripeCheckoutSession session,
        CancellationToken cancellationToken)
    {
        if (!await SessionMatchesPaymentAsync(initial, session, cancellationToken) ||
            session.PaymentStatus != "paid" ||
            session.Status != "complete")
        {
            await SetTerminalStatusAsync(initial, "RequiresReview", session.Id, cancellationToken);
            return;
        }

        if (initial.EcommerceOrderId.HasValue)
        {
            await CompleteCommercePaymentAsync(initial, session.Id, cancellationToken);
            return;
        }

        SetCallbackPrincipal(initial);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockPaymentAsync(initial.Id, cancellationToken);
        var payment = await db.PosGatewayPayments.SingleAsync(item => item.Id == initial.Id, cancellationToken);
        if (payment.Status != "Initiated")
        {
            await transaction.CommitAsync(cancellationToken);
            return;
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
        catch (Exception exception) when (exception is
                   BillingValidationException or
                   BillingConflictException or
                   InventoryValidationException or
                   InventoryConflictException or
                   KeyNotFoundException)
        {
            await transaction.RollbackAsync(cancellationToken);
            await transaction.DisposeAsync();
            db.ChangeTracker.Clear();
            await SetTerminalStatusAsync(initial, "RequiresReview", session.Id, cancellationToken);
            return;
        }

        payment.Status = "Completed";
        payment.GatewayTransactionId = session.Id;
        payment.SaleResultJson = JsonSerializer.Serialize(sale, JsonOptions);
        payment.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task CompleteCommercePaymentAsync(
        PosGatewayPayment initial,
        string sessionId,
        CancellationToken cancellationToken)
    {
        SetCallbackPrincipal(initial);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockPaymentAsync(initial.Id, cancellationToken);
        var payment = await db.PosGatewayPayments.SingleAsync(item => item.Id == initial.Id, cancellationToken);
        if (payment.Status == "Initiated")
        {
            var order = await db.CommerceOrders.SingleOrDefaultAsync(
                item => item.Id == payment.EcommerceOrderId &&
                        item.CompanyId == payment.CompanyId,
                cancellationToken);
            if (order is null || order.Status != "PendingPayment" ||
                order.PaymentStatus != "Initiated" || order.PaymentMethod != "Stripe")
            {
                payment.Status = "RequiresReview";
                if (order is not null)
                {
                    order.Status = "PaymentReview";
                    order.PaymentStatus = "Review";
                    order.UpdatedAt = DateTimeOffset.UtcNow;
                }
            }
            else
            {
                payment.Status = "Completed";
                order.Status = "Confirmed";
                order.PaymentStatus = "Paid";
                order.UpdatedAt = DateTimeOffset.UtcNow;
            }
            payment.GatewayTransactionId = sessionId;
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task SetTerminalStatusAsync(
        PosGatewayPayment initial,
        string status,
        string? sessionId,
        CancellationToken cancellationToken)
    {
        SetCallbackPrincipal(initial);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockPaymentAsync(initial.Id, cancellationToken);
        var payment = await db.PosGatewayPayments.SingleAsync(item => item.Id == initial.Id, cancellationToken);
        if (payment.Status == "Initiated")
        {
            payment.Status = status;
            if (sessionId is not null) payment.GatewayTransactionId = sessionId;
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            if (payment.EcommerceOrderId.HasValue)
            {
                var order = await db.CommerceOrders.SingleOrDefaultAsync(
                    item => item.Id == payment.EcommerceOrderId.Value &&
                            item.CompanyId == payment.CompanyId,
                    cancellationToken);
                if (order is not null)
                {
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
            }
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<PosGatewayPayment?> FindPaymentAsync(
        string transactionId,
        CancellationToken cancellationToken) =>
        await db.PosGatewayPayments.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.TransactionId == transactionId && item.GatewayProvider == "Stripe",
                cancellationToken);

    private async Task<bool> SessionMatchesPaymentAsync(
        PosGatewayPayment payment,
        StripeCheckoutSession session,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(payment.GatewayProvider, "Stripe", StringComparison.Ordinal) ||
            !string.Equals(payment.GatewayTransactionId, session.Id, StringComparison.Ordinal) ||
            !string.Equals(session.Mode, "payment", StringComparison.Ordinal) ||
            !session.Metadata.TryGetValue("transaction_id", out var transactionId) ||
            !string.Equals(transactionId, payment.TransactionId, StringComparison.Ordinal) ||
            !string.Equals(session.Currency, payment.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            return false;
        var decimalPlaces = await db.Currencies.AsNoTracking()
            .Where(item => item.Code == payment.CurrencyCode)
            .Select(item => (int?)item.DecimalPlaces)
            .SingleOrDefaultAsync(cancellationToken);
        if (!decimalPlaces.HasValue) return false;
        try
        {
            return session.AmountTotal == ToMinorUnits(payment.Amount, decimalPlaces.Value);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private async Task<string> BuildReturnUrlAsync(
        PosGatewayPayment payment,
        CancellationToken cancellationToken)
    {
        if (payment.EcommerceOrderId.HasValue)
        {
            var order = await db.CommerceOrders.IgnoreQueryFilters().AsNoTracking()
                .SingleOrDefaultAsync(
                    item => item.Id == payment.EcommerceOrderId.Value &&
                            item.TenantId == payment.TenantId &&
                            item.CompanyId == payment.CompanyId,
                    cancellationToken);
            if (order is null)
                throw new InvalidOperationException("The commerce order for this Stripe payment was not found.");
            var orderUrl = $"{_options.CommerceReturnUrl.TrimEnd('/')}/shop/{Uri.EscapeDataString(order.StoreSlug)}/order/{Uri.EscapeDataString(order.OrderNumber)}";
            return QueryHelpers.AddQueryString(orderUrl, new Dictionary<string, string?>
            {
                ["payment"] = payment.Status,
                ["stripe_transaction"] = payment.TransactionId
            });
        }

        return QueryHelpers.AddQueryString(_options.PosReturnUrl, new Dictionary<string, string?>
        {
            ["stripe_status"] = payment.Status,
            ["stripe_transaction"] = payment.TransactionId
        });
    }

    private string ApiReturnUrl(string action, string transactionId)
    {
        var baseUrl = _options.ApiBaseUrl.TrimEnd('/');
        if (!IsHttpUrl(baseUrl))
            throw new InvalidOperationException("Configure Payments:Stripe:ApiBaseUrl as an HTTP or HTTPS origin.");
        if (action == "return")
            return $"{baseUrl}/api/v1/payments/stripe/return?transactionId={Uri.EscapeDataString(transactionId)}&sessionId={{CHECKOUT_SESSION_ID}}";
        return $"{baseUrl}/api/v1/payments/stripe/cancel?transactionId={Uri.EscapeDataString(transactionId)}";
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(_options.SecretKey))
            throw new StripeGatewayUnavailableException("Stripe is not configured on this server.");
        if (string.IsNullOrWhiteSpace(_options.WebhookSecret))
            throw new StripeGatewayUnavailableException("The Stripe webhook signing secret is not configured.");
        if (!IsHttpUrl(_options.ApiBaseUrl) ||
            !IsHttpUrl(_options.PosReturnUrl) ||
            !IsHttpUrl(_options.CommerceReturnUrl))
            throw new StripeGatewayUnavailableException("Stripe return URLs are not configured.");
    }

    private static bool IsHttpUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https";

    private static bool IsEmail(string value)
    {
        try
        {
            return string.Equals(new MailAddress(value).Address, value, StringComparison.OrdinalIgnoreCase);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static long ToMinorUnits(decimal amount, int decimalPlaces)
    {
        if (decimalPlaces is < 0 or > 6)
            throw new ArgumentOutOfRangeException(nameof(decimalPlaces));
        var scale = 1m;
        for (var index = 0; index < decimalPlaces; index++) scale *= 10m;
        if (amount > (decimal)long.MaxValue / scale)
            throw new ArgumentOutOfRangeException(nameof(amount));
        var scaled = amount * scale;
        if (scaled != decimal.Truncate(scaled))
            throw new ArgumentException("The amount precision exceeds the currency precision.", nameof(amount));
        if (scaled is <= 0 or > long.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(amount));
        return decimal.ToInt64(scaled);
    }

    private static string ProductName(IReadOnlyList<PosSaleLineRequest> lines)
    {
        var name = string.Join(", ", lines.Select(line => line.Description.Trim()).Where(description => description.Length > 0));
        if (name.Length == 0) return "Point of sale purchase";
        return name.Length <= 200 ? name : name[..200];
    }

    private async Task LockPaymentAsync(long paymentId, CancellationToken cancellationToken)
    {
        if (!db.Database.IsNpgsql()) return;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"PosGatewayPayments\" WHERE \"Id\" = {paymentId} FOR UPDATE",
            cancellationToken);
    }

    private void SetCallbackPrincipal(PosGatewayPayment payment)
    {
        var context = httpContextAccessor.HttpContext
            ?? throw new InvalidOperationException("An HTTP context is required to process a Stripe payment.");
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("tenant_id", payment.TenantId.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.NameIdentifier, payment.UserId.ToString(CultureInfo.InvariantCulture))
        ], "Stripe"));
    }

    private static string? ReadString(JsonElement value, string propertyName) =>
        value.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;
}
