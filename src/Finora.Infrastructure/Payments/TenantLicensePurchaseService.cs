using System.Globalization;
using System.Net.Mail;
using System.Security.Claims;
using System.Text.Json;
using Finora.Application.Abstractions;
using Finora.Application.Billing;
using Finora.Application.Licensing;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure.Payments;

public sealed class TenantLicensePurchaseService(
    AppDbContext db,
    ITenantLicenseService licenses,
    ISslCommerzGatewayClient gateway,
    IHttpContextAccessor httpContextAccessor,
    IOptions<SslCommerzOptions> options) : ITenantLicensePurchaseService
{
    private readonly SslCommerzOptions _options = options.Value;

    public async Task<StartTenantLicensePaymentDto> StartAsync(
        long tenantId,
        long userId,
        StartTenantLicensePaymentRequest request,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var planCode = request.PlanCode.Trim().ToUpperInvariant();
        var term = NormalizeTerm(request.Term);
        var plan = await db.LicensePlans.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.Code == planCode && item.IsAvailable,
                cancellationToken);
        var errors = new Dictionary<string, string[]>();
        if (plan is null || plan.Code is not ("STARTER" or "BUSINESS"))
            throw new LicensePlanNotFoundException(planCode);
        if (term is not ("Monthly" or "Annual"))
            errors["term"] = ["Choose Monthly or Annual for this plan."];
        var priceMinorUnits = term == "Annual"
            ? plan.AnnualPriceMinorUnits
            : plan.MonthlyPriceMinorUnits;
        if (priceMinorUnits is null)
            errors["price"] = ["This plan and term do not have a configured price."];
        if (!string.Equals(plan.PriceCurrencyCode, "BDT", StringComparison.OrdinalIgnoreCase))
            errors["priceCurrencyCode"] = ["SSLCOMMERZ license payments require the plan currency to be BDT."];

        var customer = ValidateCustomer(request.CustomerName, request.Customer, errors);
        var amount = priceMinorUnits.GetValueOrDefault() / 100m;
        if (amount is < 10 or > 500000)
            errors["price"] = ["SSLCOMMERZ supports payment amounts from BDT 10.00 to BDT 500,000.00."];
        if (errors.Count != 0)
            throw new SslCommerzPaymentValidationException(errors);

        var now = DateTimeOffset.UtcNow;
        var transactionId = $"LIC-{Guid.NewGuid():N}"[..30].ToUpperInvariant();
        var payment = new TenantLicensePayment
        {
            TenantId = tenantId,
            UserId = userId,
            TransactionId = transactionId,
            PlanCode = plan.Code,
            BillingTerm = term!,
            Amount = amount,
            CurrencyCode = "BDT",
            Status = "Initiated",
            CreatedAt = now,
            UpdatedAt = now
        };
        db.TenantLicensePayments.Add(payment);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            var gatewayUrl = await gateway.InitiateAsync(
                new SslCommerzInitiationRequest(
                    transactionId,
                    amount,
                    $"{plan.Name} {term} license",
                    customer.Name,
                    customer.Details,
                    CallbackUrl("success"),
                    CallbackUrl("fail"),
                    CallbackUrl("cancel")),
                cancellationToken);
            return new StartTenantLicensePaymentDto(transactionId, gatewayUrl);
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

        var initial = await db.TenantLicensePayments.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.TransactionId == transactionId, cancellationToken);
        if (initial is null)
            return new SslCommerzCallbackResult(
                transactionId,
                "Unknown",
                callbackKind == "ipn" ? null : ReturnUrl(transactionId, "Unknown"));
        if (initial.Status != "Initiated")
            return CallbackResult(initial, initial.Status, callbackKind);

        if (callbackKind == "ipn")
        {
            var providerStatus = FormValue(form, "status");
            if (providerStatus.Equals("FAILED", StringComparison.OrdinalIgnoreCase))
                return await SetTerminalStatusAsync(initial, "Failed", callbackKind, cancellationToken);
            if (IsCancellationStatus(providerStatus))
                return await SetTerminalStatusAsync(initial, "Cancelled", callbackKind, cancellationToken);
            if (!IsApprovedStatus(providerStatus))
                return new SslCommerzCallbackResult(transactionId, "Initiated");
        }
        else if (callbackKind == "fail")
        {
            return await SetTerminalStatusAsync(initial, "Failed", callbackKind, cancellationToken);
        }
        else if (callbackKind == "cancel")
        {
            return await SetTerminalStatusAsync(initial, "Cancelled", callbackKind, cancellationToken);
        }
        else if (callbackKind != "success")
        {
            throw new ArgumentOutOfRangeException(nameof(callbackKind), "Unsupported SSLCOMMERZ callback.");
        }

        var valueId = FormValue(form, "val_id");
        if (valueId.Length == 0)
            return CallbackResult(initial, initial.Status, callbackKind);

        SslCommerzValidationResult validation;
        try
        {
            validation = await gateway.ValidateAsync(valueId, cancellationToken);
        }
        catch (SslCommerzGatewayException)
        {
            await SaveValidationIdAsync(initial, valueId, cancellationToken);
            return CallbackResult(initial, initial.Status, callbackKind);
        }

        if (!IsApprovedStatus(validation.Status))
            return await SetTerminalStatusAsync(initial, "Failed", callbackKind, cancellationToken);
        if (!string.Equals(validation.TransactionId, initial.TransactionId, StringComparison.Ordinal) ||
            !string.Equals(validation.ValueId, valueId, StringComparison.Ordinal))
            return await SetTerminalStatusAsync(
                initial, "RequiresReview", callbackKind, cancellationToken, validation.ValueId);
        if (!MatchesPaymentAmount(initial, validation) || validation.RiskLevel != 0)
            return await SetTerminalStatusAsync(
                initial, "RequiresReview", callbackKind, cancellationToken, validation.ValueId);

        return await CompletePaymentAsync(initial, validation.ValueId, callbackKind, cancellationToken);
    }

    public async Task<TenantLicensePaymentStatusDto?> GetStatusAsync(
        long tenantId,
        string transactionId,
        CancellationToken cancellationToken)
    {
        var payment = await db.TenantLicensePayments.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.TenantId == tenantId && item.TransactionId == transactionId,
                cancellationToken);
        if (payment is { Status: "Initiated", ValidationId: { Length: > 0 } validationId })
        {
            await HandleCallbackAsync(
                "success",
                new Dictionary<string, string?>
                {
                    ["tran_id"] = transactionId,
                    ["val_id"] = validationId
                },
                cancellationToken);
            payment = await db.TenantLicensePayments.AsNoTracking()
                .SingleOrDefaultAsync(
                    item => item.TenantId == tenantId && item.TransactionId == transactionId,
                    cancellationToken);
        }
        return payment is null
            ? null
            : new TenantLicensePaymentStatusDto(
                payment.TransactionId,
                payment.PlanCode,
                payment.BillingTerm,
                payment.Amount,
                payment.CurrencyCode,
                payment.Status);
    }

    private async Task SaveValidationIdAsync(
        TenantLicensePayment initial,
        string validationId,
        CancellationToken cancellationToken)
    {
        SetCallbackPrincipal(initial);
        var payment = await db.TenantLicensePayments.IgnoreQueryFilters()
            .SingleAsync(item => item.Id == initial.Id, cancellationToken);
        if (payment.Status == "Initiated")
        {
            payment.ValidationId = validationId;
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<SslCommerzCallbackResult> CompletePaymentAsync(
        TenantLicensePayment initial,
        string gatewayTransactionId,
        string callbackKind,
        CancellationToken cancellationToken)
    {
        SetCallbackPrincipal(initial);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockPaymentAsync(initial.Id, cancellationToken);
        await licenses.LockQuotaChangeAsync(initial.TenantId, cancellationToken);
        var payment = await db.TenantLicensePayments.IgnoreQueryFilters()
            .SingleAsync(item => item.Id == initial.Id, cancellationToken);
        if (payment.Status != "Initiated")
        {
            await transaction.CommitAsync(cancellationToken);
            return CallbackResult(payment, payment.Status, callbackKind);
        }

        var plan = await db.LicensePlans.IgnoreQueryFilters()
            .SingleAsync(item => item.Code == payment.PlanCode, cancellationToken);
        var license = await db.TenantLicenses.IgnoreQueryFilters()
            .SingleAsync(item => item.TenantId == payment.TenantId, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var previousPlan = license.PlanCode;
        var previousTerm = license.BillingTerm;
        var previousExpiry = license.ExpiresAt;
        var continuesCurrentTerm = license.PlanCode == plan.Code &&
                                   license.BillingTerm == payment.BillingTerm &&
                                   license.ExpiresAt > now;
        var startsFrom = continuesCurrentTerm ? license.ExpiresAt!.Value : now;
        var renewalDay = continuesCurrentTerm ? license.RenewalDay ?? startsFrom.Day : now.Day;
        license.PlanCode = plan.Code;
        license.Status = "Active";
        license.StartsAt = now;
        license.ExpiresAt = TenantLicenseBilling.AddTerm(startsFrom, payment.BillingTerm, renewalDay);
        license.CompanyLimitOverride = null;
        license.ActiveMemberLimitOverride = null;
        license.BillingTerm = payment.BillingTerm;
        license.RenewalDay = renewalDay;
        license.UpdatedAt = now;
        license.UpdatedByUserId = payment.UserId;
        license.Version++;
        payment.Status = "Completed";
        payment.GatewayTransactionId = gatewayTransactionId;
        payment.UpdatedAt = now;
        db.AuditLogs.Add(new AuditLog
        {
            TenantId = payment.TenantId,
            ActorUserId = payment.UserId,
            Action = "LicensePurchased",
            EntityType = nameof(TenantLicense),
            EntityId = payment.TenantId.ToString(CultureInfo.InvariantCulture),
            DetailsJson = JsonSerializer.Serialize(new
            {
                previousPlan,
                previousTerm,
                previousExpiry,
                planCode = license.PlanCode,
                billingTerm = license.BillingTerm,
                expiresAt = license.ExpiresAt,
                payment.TransactionId,
                payment.Amount,
                payment.CurrencyCode
            }),
            CreatedAt = now
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return CallbackResult(payment, payment.Status, callbackKind);
    }

    private async Task<SslCommerzCallbackResult> SetTerminalStatusAsync(
        TenantLicensePayment initial,
        string status,
        string callbackKind,
        CancellationToken cancellationToken,
        string? gatewayTransactionId = null)
    {
        SetCallbackPrincipal(initial);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockPaymentAsync(initial.Id, cancellationToken);
        var payment = await db.TenantLicensePayments.IgnoreQueryFilters()
            .SingleAsync(item => item.Id == initial.Id, cancellationToken);
        if (payment.Status == "Initiated")
        {
            payment.Status = status;
            payment.GatewayTransactionId = gatewayTransactionId;
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return CallbackResult(payment, payment.Status, callbackKind);
    }

    private async Task LockPaymentAsync(long paymentId, CancellationToken cancellationToken)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"TenantLicensePayments\" WHERE \"Id\" = {paymentId} FOR UPDATE",
                cancellationToken);
        }
    }

    private void SetCallbackPrincipal(TenantLicensePayment payment)
    {
        var context = httpContextAccessor.HttpContext
            ?? throw new InvalidOperationException("An HTTP context is required to process an SSLCOMMERZ callback.");
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("tenant_id", payment.TenantId.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.NameIdentifier, payment.UserId.ToString(CultureInfo.InvariantCulture))
        ], "SSLCOMMERZ"));
    }

    private SslCommerzCallbackResult CallbackResult(
        TenantLicensePayment payment,
        string status,
        string callbackKind) =>
        new(
            payment.TransactionId,
            status,
            callbackKind == "ipn" ? null : ReturnUrl(payment.TransactionId, status));

    private string ReturnUrl(string transactionId, string status)
    {
        var baseUrl = _options.LicenseReturnUrl.TrimEnd('/');
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var returnUri) ||
            returnUri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException(
                "Configure Payments:SSLCOMMERZ:LicenseReturnUrl as an HTTP or HTTPS app URL.");
        return $"{baseUrl}/settings/license?payment={Uri.EscapeDataString(status)}&transactionId={Uri.EscapeDataString(transactionId)}";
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
        if (!Uri.TryCreate(_options.LicenseReturnUrl, UriKind.Absolute, out var returnUri) ||
            returnUri.Scheme is not ("http" or "https"))
            throw new SslCommerzGatewayUnavailableException(
                "Configure Payments:SSLCOMMERZ:LicenseReturnUrl as an HTTP or HTTPS app URL.");
    }

    private static (string Name, SslCommerzCustomerDetails Details) ValidateCustomer(
        string? customerName,
        SslCommerzCustomerDetails? customer,
        Dictionary<string, string[]> errors)
    {
        var name = Required(customerName, "customerName", 50, errors);
        var email = Required(customer?.Email, "customer.email", 50, errors);
        if (email.Length > 0 && !MailAddress.TryCreate(email, out _))
            errors["customer.email"] = ["Enter a valid email address."];
        return (
            name,
            new SslCommerzCustomerDetails(
                email,
                Required(customer?.Phone, "customer.phone", 20, errors),
                Required(customer?.AddressLine1, "customer.addressLine1", 50, errors),
                Required(customer?.City, "customer.city", 50, errors),
                Required(customer?.PostalCode, "customer.postalCode", 30, errors),
                Required(customer?.Country, "customer.country", 50, errors)));
    }

    private static string Required(
        string? value,
        string field,
        int maxLength,
        Dictionary<string, string[]> errors)
    {
        var normalized = value?.Trim() ?? "";
        if (normalized.Length == 0 || normalized.Length > maxLength)
            errors[field] = [$"Enter a value between 1 and {maxLength} characters."];
        return normalized;
    }

    private static bool MatchesPaymentAmount(
        TenantLicensePayment payment,
        SslCommerzValidationResult validation) =>
        decimal.TryParse(validation.Amount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) &&
        amount == payment.Amount &&
        string.Equals(validation.Currency, payment.CurrencyCode, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(validation.CurrencyType, payment.CurrencyCode, StringComparison.OrdinalIgnoreCase) &&
        decimal.TryParse(validation.CurrencyAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var currencyAmount) &&
        currencyAmount == payment.Amount;

    private static bool IsApprovedStatus(string status) =>
        status.Equals("VALID", StringComparison.OrdinalIgnoreCase) ||
        status.Equals("VALIDATED", StringComparison.OrdinalIgnoreCase);

    private static bool IsCancellationStatus(string status) =>
        status.Equals("CANCEL", StringComparison.OrdinalIgnoreCase) ||
        status.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase) ||
        status.Equals("CANCELED", StringComparison.OrdinalIgnoreCase);

    private static string? NormalizeTerm(string? term) =>
        term?.Trim().ToUpperInvariant() switch
        {
            "MONTHLY" => "Monthly",
            "ANNUAL" => "Annual",
            _ => null
        };

    private string CallbackUrl(string callbackKind) =>
        $"{_options.CallbackBaseUrl.TrimEnd('/')}/api/v1/payments/sslcommerz/{callbackKind}";

    private static string FormValue(IReadOnlyDictionary<string, string?> form, string name) =>
        form.TryGetValue(name, out var value) ? value?.Trim() ?? "" : "";
}
