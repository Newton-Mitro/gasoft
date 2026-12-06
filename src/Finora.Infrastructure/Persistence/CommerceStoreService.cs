using System.Globalization;
using System.Net.Mail;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Finora.Application.Abstractions;
using Finora.Application.Billing;
using Finora.Application.Common;
using Finora.Application.Ecommerce;
using Finora.Application.Inventory;
using Finora.Domain.Entities;
using Finora.Infrastructure.Payments;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Finora.Infrastructure.Persistence;

public sealed class CommerceStoreService(
    AppDbContext db,
    ICurrentTenant currentTenant,
    IHttpContextAccessor httpContextAccessor,
    IBillingService billing,
    ISslCommerzPaymentService payments,
    IStripePaymentService stripePayments) : ICommerceStoreService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Regex SlugPattern = new("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant);
    private const string PendingPayment = "PendingPayment";
    private const string Confirmed = "Confirmed";
    private const string Processing = "Processing";
    private const string Packed = "Packed";
    private const string Shipped = "Shipped";
    private const string Delivered = "Delivered";

    public async Task<CommerceStoreSettingsDto?> GetSettingsAsync(
        long companyId,
        CancellationToken cancellationToken)
    {
        var company = await db.Companies.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == companyId, cancellationToken);
        if (company is null) return null;

        var settings = await db.CommerceStoreSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.CompanyId == companyId, cancellationToken);
        return settings is null
            ? new CommerceStoreSettingsDto(
                company.Id,
                company.LegalName,
                DefaultSlug(company.Id),
                company.FunctionalCurrencyCode,
                false,
                true,
                false,
                false,
                [new CommerceDeliveryMethodDto("Standard delivery", 0)],
                [])
            : ToSettingsDto(company, settings);
    }

    public async Task<PagedResultDto<CommerceCouponDto>?> GetCouponsPageAsync(
        long companyId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!await db.Companies.AnyAsync(company => company.Id == companyId, cancellationToken))
            return null;
        if (page < 1 || pageSize is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(page), "Page must be positive and page size must be between 1 and 100.");

        var settings = await db.CommerceStoreSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.CompanyId == companyId, cancellationToken);
        IReadOnlyList<CommerceCouponDto> coupons = settings is null ? [] : GetCoupons(settings);
        var totalCount = coupons.Count;
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        var normalizedPage = totalPages == 0 ? 1 : Math.Min(page, totalPages);
        var items = coupons
            .Skip((normalizedPage - 1) * pageSize)
            .Take(pageSize)
            .ToArray();
        return new PagedResultDto<CommerceCouponDto>(
            items, normalizedPage, pageSize, totalCount, totalPages);
    }

    public async Task<CommerceCouponDto?> CreateCouponAsync(
        long companyId,
        CommerceCouponDto coupon,
        CancellationToken cancellationToken)
    {
        var company = await db.Companies.SingleOrDefaultAsync(item => item.Id == companyId, cancellationToken);
        if (company is null) return null;
        var settings = await db.CommerceStoreSettings
            .SingleOrDefaultAsync(item => item.CompanyId == companyId, cancellationToken);
        List<CommerceCouponDto> coupons = settings is null ? [] : GetCoupons(settings).ToList();
        var errors = new Dictionary<string, string[]>();
        var validated = ValidateCoupons([.. coupons, coupon], errors);
        if (errors.Count != 0) throw new CommerceStoreSettingsValidationException(errors);

        if (settings is null)
        {
            settings = new CommerceStoreSettings
            {
                TenantId = company.TenantId,
                CompanyId = company.Id,
                StoreSlug = DefaultSlug(company.Id)
            };
            db.CommerceStoreSettings.Add(settings);
        }
        settings.CouponsJson = JsonSerializer.Serialize(validated, JsonOptions);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            throw new CommerceOrderConflictException("Coupon settings changed concurrently. Reload and try again.");
        }
        return validated[^1];
    }

    public async Task<CommerceCouponDto?> UpdateCouponAsync(
        long companyId,
        string code,
        CommerceCouponDto coupon,
        CancellationToken cancellationToken)
    {
        var settings = await db.CommerceStoreSettings
            .SingleOrDefaultAsync(item => item.CompanyId == companyId, cancellationToken);
        if (settings is null) return null;
        var coupons = GetCoupons(settings).ToList();
        var index = coupons.FindIndex(item => string.Equals(
            item.Code, code.Trim(), StringComparison.OrdinalIgnoreCase));
        if (index < 0) return null;

        coupons[index] = coupon;
        var errors = new Dictionary<string, string[]>();
        var validated = ValidateCoupons(coupons, errors);
        if (errors.Count != 0) throw new CommerceStoreSettingsValidationException(errors);

        settings.CouponsJson = JsonSerializer.Serialize(validated, JsonOptions);
        await db.SaveChangesAsync(cancellationToken);
        return validated[index];
    }

    public async Task<bool> DeleteCouponAsync(
        long companyId,
        string code,
        CancellationToken cancellationToken)
    {
        var settings = await db.CommerceStoreSettings
            .SingleOrDefaultAsync(item => item.CompanyId == companyId, cancellationToken);
        if (settings is null) return false;
        var coupons = GetCoupons(settings).ToList();
        var index = coupons.FindIndex(item => string.Equals(
            item.Code, code.Trim(), StringComparison.OrdinalIgnoreCase));
        if (index < 0) return false;

        coupons.RemoveAt(index);
        settings.CouponsJson = JsonSerializer.Serialize(coupons, JsonOptions);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<CommerceStoreSettingsDto?> SaveSettingsAsync(
        long companyId,
        UpdateCommerceStoreSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var company = await db.Companies.SingleOrDefaultAsync(item => item.Id == companyId, cancellationToken);
        if (company is null) return null;
        var settings = await db.CommerceStoreSettings
            .SingleOrDefaultAsync(item => item.CompanyId == companyId, cancellationToken);

        var slug = NormalizeSlug(request.StoreSlug);
        var errors = new Dictionary<string, string[]>();
        if (slug.Length is 0 or > 80 || !SlugPattern.IsMatch(slug))
            errors["storeSlug"] = ["Use 1–80 lowercase letters or digits separated by single hyphens."];
        if (!request.CashOnDeliveryEnabled && !request.SslCommerzEnabled && !request.StripeEnabled)
            errors["paymentMethods"] = ["Enable at least one checkout payment method."];
        if (request.SslCommerzEnabled && company.FunctionalCurrencyCode != "BDT")
            errors["sslCommerzEnabled"] = ["SSLCOMMERZ currently supports stores with BDT functional currency."];
        var deliveryMethods = ValidateDeliveryMethods(
            request.DeliveryMethods ?? (settings is null ? [] : GetConfiguredDeliveryMethods(settings)),
            errors);
        var coupons = ValidateCoupons(
            request.Coupons ?? (settings is null ? [] : GetCoupons(settings)),
            errors);
        if (request.IsEnabled &&
            !await db.PosSettings.AnyAsync(item => item.CompanyId == companyId, cancellationToken))
            errors["isEnabled"] = ["Complete POS setup in Finora before publishing this store."];
        if (errors.Count != 0) throw new CommerceStoreSettingsValidationException(errors);

        var existingId = settings?.Id ?? 0;
        if (await db.CommerceStoreSettings.IgnoreQueryFilters().AnyAsync(
                item => item.StoreSlug == slug && item.Id != existingId,
                cancellationToken))
            throw new CommerceOrderConflictException("That store URL is already in use.");

        if (settings is null)
        {
            settings = new CommerceStoreSettings
            {
                TenantId = company.TenantId,
                CompanyId = company.Id,
                StoreSlug = slug
            };
            db.CommerceStoreSettings.Add(settings);
        }

        settings.StoreSlug = slug;
        settings.IsEnabled = request.IsEnabled;
        settings.CashOnDeliveryEnabled = request.CashOnDeliveryEnabled;
        settings.SslCommerzEnabled = request.SslCommerzEnabled;
        settings.StripeEnabled = request.StripeEnabled;
        settings.TaxCalculationEnabled = request.TaxCalculationEnabled ?? settings.TaxCalculationEnabled;
        settings.CouponsEnabled = request.CouponsEnabled ?? settings.CouponsEnabled;
        settings.LoyaltyEnabled = request.LoyaltyEnabled ?? settings.LoyaltyEnabled;
        settings.CustomerAccountsEnabled = request.CustomerAccountsEnabled ?? settings.CustomerAccountsEnabled;
        settings.DeliveryMethodsEnabled = request.DeliveryMethodsEnabled ?? settings.DeliveryMethodsEnabled;
        settings.DeliveryMethodsJson = JsonSerializer.Serialize(deliveryMethods, JsonOptions);
        settings.CouponsJson = JsonSerializer.Serialize(coupons, JsonOptions);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            throw new CommerceOrderConflictException("That store URL is already in use.");
        }
        return ToSettingsDto(company, settings);
    }

    public async Task<PublicStoreDto?> GetStorefrontAsync(
        string storeSlug,
        CancellationToken cancellationToken)
    {
        var store = await ResolveStoreAsync(storeSlug, cancellationToken);
        if (store is null) return null;

        var products = await (
            from item in db.Items.IgnoreQueryFilters().AsNoTracking()
            join category in db.ItemCategories.IgnoreQueryFilters().AsNoTracking()
                on new { item.TenantId, item.CategoryId }
                equals new { category.TenantId, CategoryId = category.Id }
            join price in db.CompanyItemPrices.IgnoreQueryFilters().AsNoTracking()
                on new { item.TenantId, ItemId = item.Id, CompanyId = store.Company.Id }
                equals new { price.TenantId, price.ItemId, price.CompanyId }
            where item.TenantId == store.Company.TenantId &&
                  price.CurrencyCode == store.Company.FunctionalCurrencyCode &&
                  price.UnitSellingPrice.HasValue
            orderby item.Name, item.Id
            select new PublicStoreProductDto(
                item.Id,
                item.Sku,
                item.Name,
                item.BaseUnitCode,
                price.UnitSellingPrice!.Value,
                store.Company.FunctionalCurrencyCode,
                item.ImageUrl,
                item.CategoryId,
                category.Name,
                item.Description,
                0m,
                DeserializeVariantOptions(item.VariantOptionsJson)))
            .ToListAsync(cancellationToken);

        var popularityWindowStart = DateTimeOffset.UtcNow.AddDays(-90);
        var acceptedOrderLines = await db.CommerceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(order =>
                order.TenantId == store.Company.TenantId &&
                order.CompanyId == store.Company.Id &&
                order.StoreSlug == store.Settings.StoreSlug &&
                order.CreatedAt >= popularityWindowStart &&
                (order.Status == Confirmed || order.Status == Processing ||
                 order.Status == Packed || order.Status == Shipped || order.Status == Delivered))
            .OrderByDescending(order => order.CreatedAt)
            .Take(1000)
            .Select(order => order.LinesJson)
            .ToListAsync(cancellationToken);
        var popularityByProductId = acceptedOrderLines
            .SelectMany(DeserializeLines)
            .GroupBy(line => line.ProductId)
            .ToDictionary(group => group.Key, group => group.Sum(line => line.Quantity));
        products = products
            .Select(product => product with { Popularity = popularityByProductId.GetValueOrDefault(product.Id) })
            .ToList();

        return new PublicStoreDto(
            store.Settings.StoreSlug,
            store.Company.LegalName,
            store.Company.FunctionalCurrencyCode,
            store.Settings.CashOnDeliveryEnabled,
            store.Settings.SslCommerzEnabled,
            store.Settings.StripeEnabled,
            products,
            string.IsNullOrWhiteSpace(store.Company.LogoUrl)
                ? null
                : $"/api/v1/public/stores/{Uri.EscapeDataString(store.Settings.StoreSlug)}/logo?v={Uri.EscapeDataString(store.Company.LogoUrl)}",
            GetDeliveryMethods(store.Settings),
            ToCountryCode(store.Company.Country))
        {
            TaxCalculationEnabled = store.Settings.TaxCalculationEnabled,
            CouponsEnabled = store.Settings.CouponsEnabled,
            LoyaltyEnabled = store.Settings.LoyaltyEnabled,
            CustomerAccountsEnabled = store.Settings.CustomerAccountsEnabled,
            DeliveryMethodsEnabled = store.Settings.DeliveryMethodsEnabled
        };
    }

    public async Task<string?> GetStoreLogoUrlAsync(
        string storeSlug,
        CancellationToken cancellationToken)
    {
        var store = await ResolveStoreAsync(storeSlug, cancellationToken);
        return store?.Company.LogoUrl;
    }

    public async Task<PublicCommerceOrderDto> CreateOrderAsync(
        string storeSlug,
        CreateCommerceOrderRequest request,
        CancellationToken cancellationToken,
        string? authenticatedCustomerEmail = null)
    {
        var store = await ResolveStoreAsync(storeSlug, cancellationToken)
            ?? throw new CommerceStoreNotFoundException("This store is unavailable.");
        if (!string.IsNullOrWhiteSpace(authenticatedCustomerEmail))
            request = request with { Email = authenticatedCustomerEmail };
        if (request.PointsToRedeem < 0)
            throw LoyaltyValidationError("Points to redeem cannot be negative.");
        if (!store.Settings.LoyaltyEnabled && request.PointsToRedeem > 0)
            throw LoyaltyValidationError("Loyalty points are disabled for this store.");
        if (request.PointsToRedeem > 0 && string.IsNullOrWhiteSpace(authenticatedCustomerEmail))
            throw LoyaltyValidationError("Sign in to your store account to redeem loyalty points.");

        var paymentMethod = NormalizePaymentMethod(request.PaymentMethod);
        if (paymentMethod is not ("CashOnDelivery" or "SslCommerz" or "Stripe") ||
            paymentMethod == "CashOnDelivery" && !store.Settings.CashOnDeliveryEnabled ||
            paymentMethod == "SslCommerz" && !store.Settings.SslCommerzEnabled ||
            paymentMethod == "Stripe" && !store.Settings.StripeEnabled)
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["paymentMethod"] = ["Choose a payment method offered by this store."]
            });

        var fields = ValidateCustomer(request);
        if (paymentMethod == "SslCommerz" && string.IsNullOrWhiteSpace(fields.PostalCode))
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["postalCode"] = ["A postal code is required for SSLCOMMERZ checkout."]
            });
        var requestedLines = ValidateLines(request.Lines);
        var deliveryMethod = GetDeliveryMethods(store.Settings)
            .SingleOrDefault(method => string.Equals(
                method.Name,
                request.DeliveryMethod?.Trim(),
                StringComparison.OrdinalIgnoreCase));
        if (deliveryMethod is null)
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["deliveryMethod"] = ["Choose a delivery method offered by this store."]
            });
        await using var transaction = db.Database.IsNpgsql()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"CommerceStoreSettings\" WHERE \"TenantId\" = {store.Company.TenantId} AND \"CompanyId\" = {store.Company.Id} FOR UPDATE",
                cancellationToken);
        }
        var customer = await db.Parties.IgnoreQueryFilters().FirstOrDefaultAsync(
            party => party.TenantId == store.Company.TenantId &&
                     party.IsCustomer &&
                     party.Email != null &&
                     party.Email.ToLower() == fields.Email.ToLower(),
            cancellationToken);
        if (request.PointsToRedeem > 0 && customer is not null && db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"Parties\" WHERE \"TenantId\" = {store.Company.TenantId} AND \"Id\" = {customer.Id} FOR UPDATE",
                cancellationToken);
        }
        var prepared = await PrepareCheckoutAsync(
            store,
            requestedLines,
            fields.CountryCode,
            fields.Region,
            deliveryMethod,
            request.CouponCode,
            cancellationToken,
            string.IsNullOrWhiteSpace(authenticatedCustomerEmail) ? null : customer?.Id,
            request.PointsToRedeem);
        var posSettings = prepared.PosSettings;
        var saleDate = prepared.SaleDate;
        deliveryMethod = prepared.DeliveryMethod;
        var lineDtos = prepared.Lines;
        var merchandiseSubtotal = prepared.Subtotal;
        var coupon = prepared.Coupon;
        var discountTotal = prepared.DiscountTotal;
        var saleLines = prepared.SaleLines;
        var quote = prepared.Quote;
        if (request.ExpectedGrandTotal.HasValue && request.ExpectedGrandTotal.Value != quote.AmountDue)
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["quote"] = ["The checkout total changed. Refresh the quote before placing your order."]
            });

        if (customer is null)
        {
            customer = new Party
            {
                TenantId = store.Company.TenantId,
                PartyNo = $"WEB-{Guid.NewGuid():N}"[..28].ToUpperInvariant(),
                DisplayName = fields.Name,
                IsCustomer = true,
                IsSupplier = false,
                Email = fields.Email,
                Phone = fields.Phone,
                DefaultCurrencyCode = store.Company.FunctionalCurrencyCode
            };
            db.Parties.Add(customer);
            await db.SaveChangesAsync(cancellationToken);
        }

        var orderNumber = $"EC-{Guid.NewGuid():N}".ToUpperInvariant();
        var settlementAccountId = paymentMethod is "SslCommerz" or "Stripe"
            ? posSettings.CardSettlementAccountId ?? posSettings.SettlementAccountId
            : posSettings.SettlementAccountId;
        var taxCodeIds = saleLines.SelectMany(line => line.TaxCodeIds ?? [])
            .Distinct()
            .ToArray();
        var configuredTaxAccounts = JsonSerializer.Deserialize<TaxAccountMapping[]>(
            posSettings.TaxAccountsJson,
            JsonOptions)
            ?? throw new InvalidOperationException("The saved POS tax account mappings are invalid.");
        var taxAccountsByCode = configuredTaxAccounts.ToDictionary(mapping => mapping.TaxCodeId);
        var taxAccountMappings = taxCodeIds.Select(taxCodeId =>
        {
            if (taxAccountsByCode.TryGetValue(taxCodeId, out var mapping))
                return mapping;
            if (posSettings.TaxCodeId == taxCodeId && posSettings.TaxAccountId.HasValue)
                return new TaxAccountMapping(taxCodeId, posSettings.TaxAccountId.Value);
            throw new CommerceStoreNotFoundException(
                "Configure a separate tax liability account for each tax component before accepting taxable orders.");
        }).ToArray();
        var shippingRevenueAccountId = posSettings.ShippingRevenueAccountId ??
            await PosLedgerAccountDefaults.GetShippingRevenueAccountIdAsync(
                db, store.Company.TenantId, store.Company.Id, cancellationToken);
        var checkout = new CheckoutPosSaleRequest(
            customer.Id,
            $"WEB-{orderNumber[3..]}",
            $"WEBP-{orderNumber[3..]}",
            saleDate,
            store.Company.FunctionalCurrencyCode,
            1,
            saleLines,
            posSettings.WarehouseId,
            posSettings.JournalId,
            posSettings.AccountingPeriodId,
            posSettings.ReceivableAccountId,
            taxAccountMappings,
            settlementAccountId,
            posSettings.InventoryAccountId,
            posSettings.CostOfGoodsSoldAccountId,
            DiscountType: discountTotal > 0 ? "Fixed" : "None",
            DiscountValue: discountTotal,
            PointsToRedeem: request.PointsToRedeem,
            LoyaltyLiabilityAccountId: posSettings.LoyaltyLiabilityAccountId ?? 0,
            LoyaltyExpenseAccountId: posSettings.LoyaltyExpenseAccountId ?? 0,
            ApplyLoyaltyRewards: store.Settings.LoyaltyEnabled &&
                !string.IsNullOrWhiteSpace(authenticatedCustomerEmail),
            ShippingRevenueAccountId: shippingRevenueAccountId,
            ShippingRevenueAmount: deliveryMethod.Charge,
            TaxCalculationEnabledAtCheckout: store.Settings.TaxCalculationEnabled,
            LoyaltyEnabledAtCheckout: store.Settings.LoyaltyEnabled);
        var now = DateTimeOffset.UtcNow;
        var order = new CommerceOrder
        {
            TenantId = store.Company.TenantId,
            CompanyId = store.Company.Id,
            PartyId = customer.Id,
            StoreSlug = store.Settings.StoreSlug,
            OrderNumber = orderNumber,
            Status = PendingPayment,
            PaymentMethod = paymentMethod,
            PaymentStatus = paymentMethod is "SslCommerz" or "Stripe" ? "Initiated" : "Due",
            CustomerName = fields.Name,
            CustomerEmail = fields.Email,
            CustomerPhone = fields.Phone,
            AddressLine1 = fields.AddressLine1,
            AddressLine2 = fields.AddressLine2,
            City = fields.City,
            Region = fields.Region,
            PostalCode = fields.PostalCode,
            CountryCode = fields.CountryCode,
            CurrencyCode = store.Company.FunctionalCurrencyCode,
            Subtotal = merchandiseSubtotal,
            DiscountTotal = discountTotal,
            ShippingTotal = deliveryMethod.Charge,
            TaxTotal = quote.TaxTotal,
            TaxBreakdownJson = JsonSerializer.Serialize(quote.TaxComponents ?? [], JsonOptions),
            GrandTotal = quote.AmountDue,
            DeliveryMethod = deliveryMethod.Name,
            CouponCode = coupon?.Code,
            LinesJson = JsonSerializer.Serialize(lineDtos, JsonOptions),
            CheckoutRequestJson = JsonSerializer.Serialize(checkout, JsonOptions),
            CreatedAt = now,
            UpdatedAt = now
        };
        db.CommerceOrders.Add(order);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);

        string? gatewayUrl = null;
        if (paymentMethod == "SslCommerz")
        {
            try
            {
                var result = await payments.StartCommerceOrderAsync(
                    store.Company.Id,
                    order.Id,
                    new StartSslCommerzPaymentRequest(
                        checkout,
                        new SslCommerzCustomerDetails(
                            fields.Email,
                            fields.Phone,
                            fields.AddressLine1,
                            fields.City,
                            fields.PostalCode ?? "",
                            fields.CountryCode)),
                    cancellationToken);
                gatewayUrl = result.GatewayUrl;
            }
            catch (Exception exception) when (exception is
                       SslCommerzPaymentValidationException or
                       SslCommerzGatewayUnavailableException or
                       SslCommerzGatewayException)
            {
                order.Status = "PaymentFailed";
                order.PaymentStatus = "Failed";
                order.UpdatedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                throw;
            }
        }
        else if (paymentMethod == "Stripe")
        {
            try
            {
                var result = await stripePayments.StartCommerceOrderAsync(
                    store.Company.Id,
                    order.Id,
                    new StartStripePaymentRequest(checkout, order.GrandTotal, fields.Email),
                    cancellationToken);
                gatewayUrl = result.GatewayUrl;
            }
            catch (Exception exception) when (exception is
                       StripePaymentValidationException or
                       StripeGatewayUnavailableException or
                       StripeGatewayException)
            {
                order.Status = "PaymentFailed";
                order.PaymentStatus = "Failed";
                order.UpdatedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                throw;
            }
        }
        return ToPublicOrderDto(order, lineDtos, gatewayUrl);
    }

    public async Task<CommerceCheckoutQuoteDto> GetCheckoutQuoteAsync(
        string storeSlug,
        CommerceCheckoutQuoteRequest request,
        CancellationToken cancellationToken,
        string? authenticatedCustomerEmail = null)
    {
        var store = await ResolveStoreAsync(storeSlug, cancellationToken)
            ?? throw new CommerceStoreNotFoundException("This store is unavailable.");
        if (request.PointsToRedeem < 0)
            throw LoyaltyValidationError("Points to redeem cannot be negative.");
        if (!store.Settings.LoyaltyEnabled && request.PointsToRedeem > 0)
            throw LoyaltyValidationError("Loyalty points are disabled for this store.");
        if (request.PointsToRedeem > 0 && string.IsNullOrWhiteSpace(authenticatedCustomerEmail))
            throw LoyaltyValidationError("Sign in to your store account to redeem loyalty points.");

        var customer = string.IsNullOrWhiteSpace(authenticatedCustomerEmail)
            ? null
            : await FindStoreCustomerAsync(store, authenticatedCustomerEmail, cancellationToken);
        var destination = ValidateTaxDestination(request.CountryCode, request.Region);
        var requestedLines = ValidateLines(request.Lines);
        var deliveryMethod = GetDeliveryMethods(store.Settings)
            .SingleOrDefault(method => string.Equals(
                method.Name,
                request.DeliveryMethod?.Trim(),
                StringComparison.OrdinalIgnoreCase));
        if (deliveryMethod is null)
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["deliveryMethod"] = ["Choose a delivery method offered by this store."]
            });

        var prepared = await PrepareCheckoutAsync(
            store,
            requestedLines,
            destination.CountryCode,
            destination.Region,
            deliveryMethod,
            request.CouponCode,
            cancellationToken,
            customer?.Id,
            request.PointsToRedeem);

        var pointsEarned = string.IsNullOrWhiteSpace(authenticatedCustomerEmail)
            ? 0
            : prepared.Quote.PointsEarned > 0
                ? prepared.Quote.PointsEarned
                : decimal.ToInt64(decimal.Floor(Math.Max(
                    0,
                    prepared.Quote.NetTotal - prepared.Quote.PointsRedemptionAmount)));
        var maxRedeemablePoints = Math.Min(
            prepared.Quote.AvailablePoints,
            decimal.ToInt64(decimal.Floor(prepared.Quote.GrandTotal * 100m)));

        return new CommerceCheckoutQuoteDto(
            store.Company.FunctionalCurrencyCode,
            prepared.Subtotal,
            prepared.DiscountTotal,
            prepared.DeliveryMethod.Charge,
            prepared.Quote.TaxTotal,
            prepared.Quote.AmountDue,
            prepared.DeliveryMethod.Name,
            prepared.Coupon?.Code,
            prepared.Quote.TaxComponents ?? [])
        {
            AvailablePoints = prepared.Quote.AvailablePoints,
            PointsRedeemed = prepared.Quote.PointsRedeemed,
            PointsRedemptionAmount = prepared.Quote.PointsRedemptionAmount,
            PointsEarned = pointsEarned,
            MaxRedeemablePoints = maxRedeemablePoints
        };
    }

    public async Task<long> GetLoyaltyPointsAsync(
        string storeSlug,
        string authenticatedCustomerEmail,
        CancellationToken cancellationToken)
    {
        var store = await ResolveStoreAsync(storeSlug, cancellationToken)
            ?? throw new CommerceStoreNotFoundException("This store is unavailable.");
        if (!store.Settings.LoyaltyEnabled) return 0;
        var customer = await FindStoreCustomerAsync(store, authenticatedCustomerEmail, cancellationToken);
        if (customer is null) return 0;

        var balance = await db.LoyaltyPointTransactions.IgnoreQueryFilters()
            .Where(transaction =>
                transaction.TenantId == store.Company.TenantId &&
                transaction.CompanyId == store.Company.Id &&
                transaction.PartyId == customer.Id)
            .GroupBy(_ => 1)
            .Select(group => group.Sum(transaction =>
                transaction.Type == "Earn" ? transaction.Points : -transaction.Points))
            .SingleOrDefaultAsync(cancellationToken);
        var reservations = await CommerceOrderLoyaltyReservations.GetReservedPointsByPartyAsync(
            db,
            store.Company.TenantId,
            store.Company.Id,
            [customer.Id],
            cancellationToken);
        return Math.Max(0, balance - reservations.GetValueOrDefault(customer.Id));
    }

    public async Task<PublicCommerceOrderDto?> GetPublicOrderAsync(
        string storeSlug,
        string orderNumber,
        CancellationToken cancellationToken)
    {
        var store = await ResolveStoreAsync(storeSlug, cancellationToken);
        if (store is null) return null;
        var order = await db.CommerceOrders.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.TenantId == store.Company.TenantId &&
                        item.CompanyId == store.Company.Id &&
                        item.OrderNumber == orderNumber,
                cancellationToken);
        return order is null
            ? null
            : ToPublicOrderDto(order, DeserializeLines(order.LinesJson), null);
    }

    public async Task<CommerceCouponValidationDto> ValidateCouponAsync(
        string storeSlug,
        ValidateCommerceCouponRequest request,
        CancellationToken cancellationToken)
    {
        var store = await ResolveStoreAsync(storeSlug, cancellationToken)
            ?? throw new CommerceStoreNotFoundException("This store is unavailable.");
        if (!store.Settings.CouponsEnabled)
            return new CommerceCouponValidationDto(false, "Coupons are disabled for this store.", null, 0);
        var deliveryMethod = GetDeliveryMethods(store.Settings)
            .SingleOrDefault(method => string.Equals(
                method.Name,
                request.DeliveryMethod?.Trim(),
                StringComparison.OrdinalIgnoreCase));
        if (deliveryMethod is null)
            return new CommerceCouponValidationDto(false, "Choose a delivery method first.", null, 0);
        CommerceCouponDto? coupon;
        try
        {
            coupon = FindCoupon(store.Settings, request.Code);
        }
        catch (CommerceOrderValidationException exception)
        {
            return new CommerceCouponValidationDto(
                false,
                exception.Errors.Values.SelectMany(messages => messages).FirstOrDefault(),
                null,
                0);
        }
        if (coupon is null)
            return new CommerceCouponValidationDto(false, "Enter a coupon code.", null, 0);
        decimal discount;
        try
        {
            discount = CalculateCouponDiscount(coupon, request.Subtotal, store.Company.FunctionalCurrencyCode);
        }
        catch (CommerceOrderValidationException exception)
        {
            return new CommerceCouponValidationDto(
                false,
                exception.Errors.Values.SelectMany(messages => messages).FirstOrDefault(),
                null,
                0);
        }
        if (coupon.UsageLimit.HasValue)
        {
            var usageCount = await db.CommerceOrders.IgnoreQueryFilters().CountAsync(
                order => order.TenantId == store.Company.TenantId &&
                         order.CompanyId == store.Company.Id &&
                         order.CouponCode == coupon.Code &&
                         order.Status != "PaymentFailed" &&
                         order.Status != "PaymentCancelled",
                cancellationToken);
            if (usageCount >= coupon.UsageLimit.Value)
                return new CommerceCouponValidationDto(false, "This coupon has reached its usage limit.", null, 0);
        }
        return new CommerceCouponValidationDto(true, null, coupon.Code, discount);
    }

    private async Task EnsureCouponUsageAvailableAsync(
        ResolvedStore store,
        CommerceCouponDto? coupon,
        CancellationToken cancellationToken)
    {
        if (coupon?.UsageLimit is not { } usageLimit) return;
        var usageCount = await db.CommerceOrders.IgnoreQueryFilters().CountAsync(
            order => order.TenantId == store.Company.TenantId &&
                     order.CompanyId == store.Company.Id &&
                     order.CouponCode == coupon.Code &&
                     order.Status != "PaymentFailed" &&
                     order.Status != "PaymentCancelled",
            cancellationToken);
        if (usageCount >= usageLimit)
            throw CouponValidationError("This coupon has reached its usage limit.");
    }

    public async Task<IReadOnlyList<CommerceOrderAdminDto>> GetOrdersAsync(
        long companyId,
        CancellationToken cancellationToken)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        var orders = await db.CommerceOrders.AsNoTracking()
            .Where(item => item.CompanyId == companyId)
            .OrderByDescending(item => item.CreatedAt)
            .Take(500)
            .ToListAsync(cancellationToken);
        return orders.Select(ToAdminDto).ToArray();
    }

    public async Task<PagedResultDto<CommerceOrderAdminDto>> GetOrdersPageAsync(
        long companyId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await EnsureCompanyAsync(companyId, cancellationToken);
        var result = await PagedQuery.ToPageAsync(
            db.CommerceOrders.AsNoTracking()
                .Where(item => item.CompanyId == companyId)
                .OrderByDescending(item => item.CreatedAt)
                .ThenByDescending(item => item.Id),
            page,
            pageSize,
            order => order,
            cancellationToken);
        return new PagedResultDto<CommerceOrderAdminDto>(
            result.Items.Select(ToAdminDto).ToArray(),
            result.Page,
            result.PageSize,
            result.TotalCount,
            result.TotalPages);
    }

    public async Task<CommerceOrderAdminDto?> FulfillOrderAsync(
        long companyId,
        long orderId,
        FulfillCommerceOrderRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = db.Database.IsNpgsql()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"CommerceOrders\" WHERE \"TenantId\" = {currentTenant.TenantId} AND \"CompanyId\" = {companyId} AND \"Id\" = {orderId} FOR UPDATE",
                cancellationToken);
        }
        var order = await db.CommerceOrders.SingleOrDefaultAsync(
            item => item.Id == orderId && item.CompanyId == companyId,
            cancellationToken);
        if (order is null) return null;
        if (order.Status != Confirmed || order.SalesInvoiceId.HasValue)
            throw new CommerceOrderConflictException("Only confirmed orders can begin processing.");
        if (order.PaymentMethod == "CashOnDelivery" &&
            order.PaymentStatus != "Paid" &&
            !request.PaymentReceived)
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["paymentReceived"] = ["Confirm that payment was collected before fulfilling a cash-on-delivery order."]
            });
        if ((order.PaymentMethod is "SslCommerz" or "Stripe") && order.PaymentStatus != "Paid")
            throw new CommerceOrderConflictException("The online payment must be verified before fulfillment.");

        var checkout = JsonSerializer.Deserialize<CheckoutPosSaleRequest>(order.CheckoutRequestJson, JsonOptions)
            ?? throw new InvalidOperationException("The saved commerce checkout request is invalid.");
        checkout = checkout with { LoyaltyReservationOrderId = order.Id };
        var paymentMethod = (order.PaymentMethod is "SslCommerz" or "Stripe") ? "Card" : "Cash";
        var sale = checkout with
        {
            Tenders =
            [
                new PosPaymentTenderRequest(
                    paymentMethod,
                    order.GrandTotal,
                    checkout.SettlementAccountId)
            ]
        };
        var result = await billing.CheckoutCommerceSaleAsync(companyId, sale, cancellationToken);
        order.SalesInvoiceId = result.Invoice.Id;
        order.Status = Processing;
        order.PaymentStatus = "Paid";
        order.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return ToAdminDto(order);
    }

    public async Task<CommerceOrderAdminDto?> UpdateOrderStatusAsync(
        long companyId,
        long orderId,
        UpdateCommerceOrderStatusRequest request,
        CancellationToken cancellationToken)
    {
        var requestedStatus = request.Status?.Trim() ?? "";
        if (requestedStatus == Confirmed)
        {
            await using var paymentTransaction = db.Database.IsNpgsql()
                ? await db.Database.BeginTransactionAsync(cancellationToken)
                : null;
            if (db.Database.IsNpgsql())
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM \"CommerceOrders\" WHERE \"TenantId\" = {currentTenant.TenantId} AND \"CompanyId\" = {companyId} AND \"Id\" = {orderId} FOR UPDATE",
                    cancellationToken);
            }
            var pendingCodOrder = await db.CommerceOrders.SingleOrDefaultAsync(
                item => item.Id == orderId && item.CompanyId == companyId,
                cancellationToken);
            if (pendingCodOrder is null) return null;
            if (pendingCodOrder.Status != PendingPayment ||
                pendingCodOrder.PaymentMethod != "CashOnDelivery" ||
                !request.PaymentReceived)
                throw new CommerceOrderConflictException(
                    "Only cash-on-delivery orders can be confirmed manually after payment is collected.");
            pendingCodOrder.PaymentStatus = "Paid";
            pendingCodOrder.Status = Confirmed;
            pendingCodOrder.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            if (paymentTransaction is not null)
                await paymentTransaction.CommitAsync(cancellationToken);
            return ToAdminDto(pendingCodOrder);
        }

        if (requestedStatus == Processing)
        {
            return await FulfillOrderAsync(
                companyId,
                orderId,
                new FulfillCommerceOrderRequest(PaymentReceived: false),
                cancellationToken);
        }

        await using var transaction = db.Database.IsNpgsql()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM \"CommerceOrders\" WHERE \"TenantId\" = {currentTenant.TenantId} AND \"CompanyId\" = {companyId} AND \"Id\" = {orderId} FOR UPDATE",
                cancellationToken);
        }
        var order = await db.CommerceOrders.SingleOrDefaultAsync(
            item => item.Id == orderId && item.CompanyId == companyId,
            cancellationToken);
        if (order is null) return null;
        var nextStatus = order.Status switch
        {
            Processing => Packed,
            Packed => Shipped,
            Shipped => Delivered,
            _ => null
        };
        if (requestedStatus != nextStatus)
            throw new CommerceOrderConflictException("Orders must move from Processing to Packed to Shipped to Delivered.");

        order.Status = requestedStatus;
        order.UpdatedAt = DateTimeOffset.UtcNow;
        if (requestedStatus == Delivered) order.FulfilledAt = order.UpdatedAt;
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return ToAdminDto(order);
    }

    private async Task<ResolvedStore?> ResolveStoreAsync(
        string storeSlug,
        CancellationToken cancellationToken)
    {
        var slug = NormalizeSlug(storeSlug);
        if (slug.Length == 0) return null;
        return await (
            from settings in db.CommerceStoreSettings.IgnoreQueryFilters().AsNoTracking()
            join company in db.Companies.IgnoreQueryFilters().AsNoTracking()
                on new { settings.TenantId, settings.CompanyId }
                equals new { company.TenantId, CompanyId = company.Id }
            join tenant in db.Tenants.IgnoreQueryFilters().AsNoTracking()
                on settings.TenantId equals tenant.Id
            where settings.StoreSlug == slug &&
                  settings.IsEnabled &&
                  tenant.Status == "active"
            select new ResolvedStore(company, settings))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private Task<Party?> FindStoreCustomerAsync(
        ResolvedStore store,
        string email,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        return db.Parties.IgnoreQueryFilters().FirstOrDefaultAsync(
            party => party.TenantId == store.Company.TenantId &&
                     party.IsCustomer &&
                     party.Email != null &&
                     party.Email.ToLower() == normalizedEmail,
            cancellationToken);
    }

    private async Task EnsureCompanyAsync(long companyId, CancellationToken cancellationToken)
    {
        if (!await db.Companies.AnyAsync(item => item.Id == companyId, cancellationToken))
            throw new KeyNotFoundException("Company was not found in this tenant.");
    }

    private void SetSystemPrincipal(long tenantId)
    {
        var context = httpContextAccessor.HttpContext
            ?? throw new InvalidOperationException("An HTTP context is required for public commerce operations.");
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("tenant_id", tenantId.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.NameIdentifier, "0")
        ], "PublicCommerce"));
    }

    private static ValidatedCustomer ValidateCustomer(CreateCommerceOrderRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        var name = Required(request.CustomerName, 250, "customerName", errors);
        var email = Required(request.Email, 320, "email", errors);
        if (email.Length > 0 && !MailAddress.TryCreate(email, out _))
            errors["email"] = ["Enter a valid email address."];
        var phone = Required(request.Phone, 40, "phone", errors);
        var line1 = Required(request.AddressLine1, 200, "addressLine1", errors);
        var city = Required(request.City, 100, "city", errors);
        var country = Required(request.CountryCode, 2, "countryCode", errors).ToUpperInvariant();
        if (country.Length != 2 || country.Any(character => !char.IsAsciiLetter(character)))
            errors["countryCode"] = ["Enter a two-letter country code."];
        var line2 = Optional(request.AddressLine2, 200, "addressLine2", errors);
        var region = Optional(request.Region, 100, "region", errors);
        if (country == "CA")
        {
            region = NormalizeCanadianRegion(region);
            if (region is null)
                errors["region"] = ["Choose a valid Canadian province or territory for tax calculation."];
        }
        var postalCode = Optional(request.PostalCode, 20, "postalCode", errors);
        if (errors.Count != 0) throw new CommerceOrderValidationException(errors);
        return new ValidatedCustomer(name, email, phone, line1, line2, city, region, postalCode, country);
    }

    private static (string CountryCode, string? Region) ValidateTaxDestination(
        string? countryCode,
        string? regionCode)
    {
        var errors = new Dictionary<string, string[]>();
        var country = Required(countryCode, 2, "countryCode", errors).ToUpperInvariant();
        if (country.Length != 2 || country.Any(character => !char.IsAsciiLetter(character)))
            errors["countryCode"] = ["Enter a two-letter country code."];
        var region = Optional(regionCode, 100, "region", errors);
        if (country == "CA")
        {
            region = NormalizeCanadianRegion(region);
            if (region is null)
                errors["region"] = ["Choose a valid Canadian province or territory for tax calculation."];
        }
        if (errors.Count != 0) throw new CommerceOrderValidationException(errors);
        return (country, region);
    }

    private async Task<long[]> ResolveTaxCodeIdsAsync(
        Company company,
        long taxCategoryId,
        string destinationCountryCode,
        string? destinationRegionCode,
        DateOnly documentDate,
        CancellationToken cancellationToken)
    {
        if (taxCategoryId == TaxCategorySeed.ExemptId) return [];

        var canadaId = 124L;
        var isCanadianDestination = destinationCountryCode == "CA";
        long[] jurisdictionIds;
        long[] requiredRegistrationIds;
        if (isCanadianDestination)
        {
            var regionCode = destinationRegionCode
                ?? throw new CommerceOrderValidationException(new Dictionary<string, string[]>
                {
                    ["region"] = ["Choose a Canadian province or territory to calculate tax."]
                });
            var regionId = await db.TaxJurisdictions
                .Where(jurisdiction => jurisdiction.CountryCode == "CA" && jurisdiction.RegionCode == regionCode)
                .Select(jurisdiction => jurisdiction.Id)
                .SingleOrDefaultAsync(cancellationToken);
            if (regionId == 0)
                throw new CommerceOrderValidationException(new Dictionary<string, string[]>
                {
                    ["region"] = ["Choose a supported Canadian province or territory."]
                });

            var isHstProvince = regionCode is "NB" or "NL" or "NS" or "ON" or "PE";
            var hasProvincialTax = regionCode is "BC" or "MB" or "QC" or "SK";
            jurisdictionIds = taxCategoryId == TaxCategorySeed.ZeroRatedId
                ? [canadaId]
                : isHstProvince
                    ? [regionId]
                    : hasProvincialTax ? [canadaId, regionId] : [canadaId];
            requiredRegistrationIds = taxCategoryId == TaxCategorySeed.ZeroRatedId
                ? [canadaId]
                : jurisdictionIds;
        }
        else
        {
            var countryJurisdictionId = await db.TaxJurisdictions
                .Where(jurisdiction => jurisdiction.CountryCode == destinationCountryCode &&
                                       jurisdiction.Code == destinationCountryCode)
                .Select(jurisdiction => jurisdiction.Id)
                .SingleOrDefaultAsync(cancellationToken);
            if (countryJurisdictionId == 0)
                throw new CommerceOrderValidationException(new Dictionary<string, string[]>
                {
                    ["countryCode"] = ["The destination country has no supported tax jurisdiction."]
                });

            jurisdictionIds = [countryJurisdictionId];
            requiredRegistrationIds = [countryJurisdictionId];
        }

        var registrationIds = await db.TenantTaxRegistrations
            .Where(registration => registration.CompanyId == company.Id)
            .Select(registration => registration.JurisdictionId)
            .ToArrayAsync(cancellationToken);
        if (!isCanadianDestination && !registrationIds.Contains(requiredRegistrationIds[0]))
            return [];
        if (requiredRegistrationIds.Any(id => !registrationIds.Contains(id)))
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["tax"] = ["Add the required tax registrations for the destination before accepting this order."]
            });

        var codes = await (
            from code in db.TaxCodes
            join rate in db.TaxRates on code.Id equals rate.TaxCodeId
            where code.CategoryId == taxCategoryId &&
                  jurisdictionIds.Contains(code.JurisdictionId) &&
                  ((code.TenantId == null && code.CompanyId == null) ||
                   (code.TenantId == company.TenantId && code.CompanyId == company.Id)) &&
                  rate.ValidFrom <= documentDate &&
                  (rate.ValidTo == null || rate.ValidTo >= documentDate)
            select new
            {
                code.Id,
                code.Code,
                code.TaxType,
                code.JurisdictionId,
                code.TenantId,
                rate.RatePercent
            }).ToListAsync(cancellationToken);
        var selectedCodeGroups = codes
            .GroupBy(code => (code.JurisdictionId, code.Code))
            .Select(group => group.Any(code => code.TenantId.HasValue)
                ? group.Where(code => code.TenantId.HasValue).ToArray()
                : group.ToArray())
            .ToArray();
        if (selectedCodeGroups.Any(group => group.Length != 1))
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["tax"] = ["Each selected tax code must have exactly one effective rate."]
            });
        var selectedCodes = selectedCodeGroups.Select(group => group[0]).ToArray();
        if (selectedCodes.Length == 0)
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["tax"] = ["Configure effective tax codes for the product tax class and destination."]
            });

        return selectedCodes.Select(code => code.Id).ToArray();
    }

    private static string? NormalizeCanadianRegion(string? region)
    {
        if (string.IsNullOrWhiteSpace(region)) return null;
        var normalized = region.Trim().ToUpperInvariant();
        return normalized switch
        {
            "AB" or "ALBERTA" => "AB",
            "BC" or "BRITISH COLUMBIA" => "BC",
            "MB" or "MANITOBA" => "MB",
            "NB" or "NEW BRUNSWICK" => "NB",
            "NL" or "NEWFOUNDLAND AND LABRADOR" or "NEWFOUNDLAND" => "NL",
            "NS" or "NOVA SCOTIA" => "NS",
            "NT" or "NORTHWEST TERRITORIES" => "NT",
            "NU" or "NUNAVUT" => "NU",
            "ON" or "ONTARIO" => "ON",
            "PE" or "PEI" or "PRINCE EDWARD ISLAND" => "PE",
            "QC" or "QUEBEC" => "QC",
            "SK" or "SASKATCHEWAN" => "SK",
            "YT" or "YUKON" => "YT",
            _ => null
        };
    }

    private static string? ToCountryCode(string? country)
    {
        if (string.IsNullOrWhiteSpace(country)) return null;
        var normalized = country.Trim();
        if (normalized.Length == 2 && normalized.All(char.IsAsciiLetter))
            return normalized.ToUpperInvariant();

        return CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Select(culture => new RegionInfo(culture.Name))
            .FirstOrDefault(region =>
                string.Equals(region.EnglishName, normalized, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(region.NativeName, normalized, StringComparison.OrdinalIgnoreCase))
            ?.TwoLetterISORegionName;
    }

    private static IReadOnlyList<CreateCommerceOrderLineRequest> ValidateLines(
        IReadOnlyList<CreateCommerceOrderLineRequest>? lines)
    {
        if (lines is null || lines.Count is < 1 or > 50)
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["lines"] = ["An order must contain between 1 and 50 product lines."]
            });
        if (lines.Any(line => line is null || line.ProductId <= 0 || line.Quantity <= 0))
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["lines"] = ["Choose valid products and quantities."]
            });
        return lines;
    }

    private static IReadOnlyList<CommerceDeliveryMethodDto> ValidateDeliveryMethods(
        IReadOnlyList<CommerceDeliveryMethodDto>? methods,
        Dictionary<string, string[]> errors)
    {
        if (methods?.Any(method => method is null || string.IsNullOrWhiteSpace(method.Name)) == true)
        {
            errors["deliveryMethods"] = ["Every delivery method needs a name."];
            return [];
        }
        var normalized = methods?.Select(method =>
            new CommerceDeliveryMethodDto(method.Name.Trim(), method.Charge)).ToArray()
            ?? [new CommerceDeliveryMethodDto("Standard delivery", 0)];
        if (normalized.Length is < 1 or > 20 ||
            normalized.Any(method => method.Name.Length is 0 or > 120 ||
                                     method.Charge < 0 ||
                                     method.Charge > 99_999_999_999_999.999999m ||
                                     decimal.Round(method.Charge, 6) != method.Charge) ||
            normalized.Select(method => method.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != normalized.Length)
            errors["deliveryMethods"] =
                ["Add 1–20 unique delivery methods with a non-negative charge (up to 6 decimal places)."];
        return normalized;
    }

    private static IReadOnlyList<CommerceCouponDto> ValidateCoupons(
        IReadOnlyList<CommerceCouponDto>? coupons,
        Dictionary<string, string[]> errors)
    {
        if (coupons?.Any(coupon => coupon is null || string.IsNullOrWhiteSpace(coupon.Code) ||
                                  string.IsNullOrWhiteSpace(coupon.DiscountType)) == true)
        {
            errors["coupons"] = ["Every coupon needs a code and discount type."];
            return [];
        }
        var normalized = coupons?.Select(coupon => coupon with
        {
            Code = coupon.Code.Trim().ToUpperInvariant(),
            DiscountType = coupon.DiscountType.Trim().ToLowerInvariant()
        }).ToArray() ?? [];
        if (normalized.Length > 100 ||
            normalized.Any(coupon =>
                coupon.Code.Length is < 2 or > 40 ||
                !Regex.IsMatch(coupon.Code, "^[A-Z0-9][A-Z0-9_-]*$", RegexOptions.CultureInvariant) ||
                coupon.DiscountType is not ("percentage" or "fixed") ||
                coupon.DiscountValue <= 0 ||
                coupon.DiscountValue > 99_999_999_999_999.999999m ||
                coupon.DiscountType == "percentage" && coupon.DiscountValue >= 100 ||
                decimal.Round(coupon.DiscountValue, 6) != coupon.DiscountValue ||
                coupon.MinimumSubtotal < 0 ||
                decimal.Round(coupon.MinimumSubtotal, 6) != coupon.MinimumSubtotal ||
                coupon.UsageLimit is <= 0) ||
            normalized.Select(coupon => coupon.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count() != normalized.Length)
            errors["coupons"] =
                ["Coupons must have unique codes and valid fixed or percentage discounts, minimum subtotals, and positive usage limits."];
        return normalized;
    }

    private static IReadOnlyList<CommerceDeliveryMethodDto> GetDeliveryMethods(CommerceStoreSettings settings)
    {
        if (!settings.DeliveryMethodsEnabled)
            return [new CommerceDeliveryMethodDto("Standard delivery", 0)];
        return GetConfiguredDeliveryMethods(settings);
    }

    private static IReadOnlyList<CommerceDeliveryMethodDto> GetConfiguredDeliveryMethods(
        CommerceStoreSettings settings)
    {
        var methods = JsonSerializer.Deserialize<List<CommerceDeliveryMethodDto>>(
            settings.DeliveryMethodsJson,
            JsonOptions);
        return methods is { Count: > 0 }
            ? methods
            : [new CommerceDeliveryMethodDto("Standard delivery", 0)];
    }

    private static IReadOnlyList<CommerceCouponDto> GetCoupons(CommerceStoreSettings settings) =>
        JsonSerializer.Deserialize<List<CommerceCouponDto>>(settings.CouponsJson, JsonOptions) ?? [];

    private static CommerceCouponDto? FindCoupon(CommerceStoreSettings settings, string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        if (!settings.CouponsEnabled)
            throw CouponValidationError("Coupons are disabled for this store.");
        var normalized = code.Trim().ToUpperInvariant();
        return GetCoupons(settings).SingleOrDefault(coupon => coupon.Code == normalized)
            ?? throw CouponValidationError("Enter a valid coupon code.");
    }

    private static decimal CalculateCouponDiscount(
        CommerceCouponDto? coupon,
        decimal subtotal,
        string currencyCode)
    {
        if (subtotal < 0 || subtotal > 99_999_999_999_999.999999m)
            throw CouponValidationError("The order subtotal is invalid.");
        if (coupon is null) return 0;
        if (coupon.ExpiresOn.HasValue && coupon.ExpiresOn.Value < DateOnly.FromDateTime(DateTime.UtcNow))
            throw CouponValidationError("This coupon has expired.");
        if (subtotal < coupon.MinimumSubtotal)
            throw CouponValidationError(
                $"This coupon requires a minimum subtotal of {coupon.MinimumSubtotal:0.00} {currencyCode}.");
        var amount = coupon.DiscountType == "percentage"
            ? decimal.Round(subtotal * coupon.DiscountValue / 100m, 2, MidpointRounding.AwayFromZero)
            : coupon.DiscountValue;
        if (amount <= 0 || amount >= subtotal)
            throw CouponValidationError("This coupon does not apply to the current order.");
        return amount;
    }

    private static CommerceOrderValidationException CouponValidationError(string message) =>
        new(new Dictionary<string, string[]> { ["couponCode"] = [message] });

    private static CommerceOrderValidationException LoyaltyValidationError(string message) =>
        new(new Dictionary<string, string[]> { ["pointsToRedeem"] = [message] });

    private static IReadOnlyDictionary<string, string> ValidateVariantSelection(
        IReadOnlyDictionary<string, string>? selection,
        string optionsJson,
        string productName)
    {
        var options = DeserializeVariantOptions(optionsJson);
        var selected = selection ?? new Dictionary<string, string>();
        if (options.Count != selected.Count)
            throw VariantSelectionError(productName);

        var normalized = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var option in options)
        {
            var value = selected.FirstOrDefault(pair =>
                string.Equals(pair.Key, option.Name, StringComparison.OrdinalIgnoreCase)).Value;
            var allowed = option.Values.FirstOrDefault(item =>
                string.Equals(item, value, StringComparison.OrdinalIgnoreCase));
            if (allowed is null) throw VariantSelectionError(productName);
            normalized.Add(option.Name, allowed);
        }
        return normalized;
    }

    private static CommerceOrderValidationException VariantSelectionError(string productName) =>
        new(new Dictionary<string, string[]>
        {
            ["lines"] = [$"Choose valid variant options for {productName}."]
        });

    private static IReadOnlyList<ItemVariantOptionDto> DeserializeVariantOptions(string json) =>
        JsonSerializer.Deserialize<List<ItemVariantOptionDto>>(json, JsonOptions)
        ?? throw new InvalidOperationException("The saved product variant options are invalid.");

    private static PosSaleLineRequest[] BuildCheckoutSaleLines(
        IReadOnlyList<CreateCommerceOrderLineRequest> requestedLines,
        IReadOnlyList<CommerceOrderLineDto> orderLines,
        IReadOnlyDictionary<CreateCommerceOrderLineRequest, IReadOnlyDictionary<string, string>> selections,
        IReadOnlyDictionary<long, long[]> taxCodeIdsByProduct,
        PosSettings posSettings,
        decimal shippingTotal,
        decimal subtotal)
    {
        var lines = new PosSaleLineRequest[requestedLines.Count];
        var shippingAllocated = 0m;
        for (var index = 0; index < requestedLines.Count; index++)
        {
            var line = requestedLines[index];
            var lineTotal = index == requestedLines.Count - 1
                ? shippingTotal - shippingAllocated
                : subtotal == 0
                    ? decimal.Round(shippingTotal / requestedLines.Count, 6, MidpointRounding.AwayFromZero)
                    : decimal.Round(shippingTotal * orderLines[index].Total / subtotal, 6, MidpointRounding.AwayFromZero);
            shippingAllocated += lineTotal;
            var variantText = selections[line].Count == 0
                ? ""
                : $" ({string.Join(", ", selections[line].Select(pair => $"{pair.Key}: {pair.Value}"))})";
            var unitPrice = decimal.Round(
                orderLines[index].UnitPrice + lineTotal / orderLines[index].Quantity,
                6,
                MidpointRounding.AwayFromZero);
            var taxCodeIds = taxCodeIdsByProduct[line.ProductId];
            lines[index] = new PosSaleLineRequest(
                line.ProductId,
                $"{orderLines[index].Name}{variantText}",
                posSettings.RevenueAccountId,
                taxCodeIds.Length > 0 ? taxCodeIds[0] : null,
                line.Quantity,
                unitPrice,
                taxCodeIds);
        }
        return lines;
    }

    private static string Required(
        string? value,
        int maxLength,
        string field,
        Dictionary<string, string[]> errors)
    {
        var normalized = value?.Trim() ?? "";
        if (normalized.Length is 0 || normalized.Length > maxLength)
            errors[field] = [$"Enter a value between 1 and {maxLength} characters."];
        return normalized;
    }

    private static string? Optional(
        string? value,
        int maxLength,
        string field,
        Dictionary<string, string[]> errors)
    {
        var normalized = value?.Trim();
        if (normalized?.Length > maxLength)
            errors[field] = [$"The value must be at most {maxLength} characters."];
        return string.IsNullOrEmpty(normalized) ? null : normalized;
    }

    private static string NormalizePaymentMethod(string? paymentMethod) =>
        paymentMethod?.Trim() switch
        {
            "CashOnDelivery" => "CashOnDelivery",
            "SslCommerz" => "SslCommerz",
            "Stripe" => "Stripe",
            _ => ""
        };

    private static string NormalizeSlug(string? slug) => slug?.Trim().ToLowerInvariant() ?? "";

    private static string DefaultSlug(long companyId) => $"store-{companyId}";

    private static bool IsUniqueConstraintViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static CommerceStoreSettingsDto ToSettingsDto(Company company, CommerceStoreSettings settings) =>
        new(
            company.Id,
            company.LegalName,
            settings.StoreSlug,
            company.FunctionalCurrencyCode,
            settings.IsEnabled,
            settings.CashOnDeliveryEnabled,
            settings.SslCommerzEnabled,
            settings.StripeEnabled,
            GetConfiguredDeliveryMethods(settings),
            GetCoupons(settings))
        {
            TaxCalculationEnabled = settings.TaxCalculationEnabled,
            CouponsEnabled = settings.CouponsEnabled,
            LoyaltyEnabled = settings.LoyaltyEnabled,
            CustomerAccountsEnabled = settings.CustomerAccountsEnabled,
            DeliveryMethodsEnabled = settings.DeliveryMethodsEnabled
        };

    private static PublicCommerceOrderDto ToPublicOrderDto(
        CommerceOrder order,
        IReadOnlyList<CommerceOrderLineDto> lines,
        string? gatewayUrl) =>
        new(
            order.StoreSlug,
            order.OrderNumber,
            order.Status,
            order.PaymentMethod,
            order.PaymentStatus,
            order.CurrencyCode,
            order.Subtotal,
            order.DiscountTotal,
            order.ShippingTotal,
            order.TaxTotal,
            order.GrandTotal,
            lines,
            gatewayUrl,
            order.DeliveryMethod,
            order.CouponCode,
            DeserializeTaxBreakdown(order.TaxBreakdownJson));

    private static CommerceOrderAdminDto ToAdminDto(CommerceOrder order) =>
        new(
            order.Id,
            order.OrderNumber,
            order.Status,
            order.PaymentMethod,
            order.PaymentStatus,
            order.CustomerName,
            order.CustomerEmail,
            order.CustomerPhone,
            order.AddressLine1,
            order.AddressLine2,
            order.City,
            order.Region,
            order.PostalCode,
            order.CountryCode,
            order.CurrencyCode,
            order.Subtotal,
            order.DiscountTotal,
            order.ShippingTotal,
            order.TaxTotal,
            order.GrandTotal,
            order.CreatedAt,
            order.FulfilledAt,
            order.SalesInvoiceId,
            DeserializeLines(order.LinesJson),
            order.DeliveryMethod,
            order.CouponCode,
            DeserializeTaxBreakdown(order.TaxBreakdownJson));

    private static IReadOnlyList<TaxComponentDto> DeserializeTaxBreakdown(string json) =>
        JsonSerializer.Deserialize<TaxComponentDto[]>(json, JsonOptions)
        ?? throw new InvalidOperationException("The saved commerce order tax breakdown is invalid.");

    private static IReadOnlyList<CommerceOrderLineDto> DeserializeLines(string json) =>
        JsonSerializer.Deserialize<List<CommerceOrderLineDto>>(json, JsonOptions)
        ?? throw new InvalidOperationException("The saved commerce order lines are invalid.");

    private async Task<PreparedCheckout> PrepareCheckoutAsync(
        ResolvedStore store,
        IReadOnlyList<CreateCommerceOrderLineRequest> requestedLines,
        string destinationCountryCode,
        string? destinationRegionCode,
        CommerceDeliveryMethodDto deliveryMethod,
        string? couponCode,
        CancellationToken cancellationToken,
        long? customerPartyId = null,
        long pointsToRedeem = 0)
    {
        SetSystemPrincipal(store.Company.TenantId);
        var posSettings = await db.PosSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.CompanyId == store.Company.Id, cancellationToken)
            ?? throw new CommerceStoreNotFoundException("This store is not ready to accept orders.");
        var items = await (
            from item in db.Items
            join price in db.CompanyItemPrices
                on new { item.TenantId, ItemId = item.Id, CompanyId = store.Company.Id }
                equals new { price.TenantId, price.ItemId, price.CompanyId }
            join unit in db.UnitsOfMeasure on item.BaseUnitCode equals unit.Code
            where item.TenantId == store.Company.TenantId &&
                  price.CurrencyCode == store.Company.FunctionalCurrencyCode &&
                  price.UnitSellingPrice.HasValue
            select new
            {
                Item = item,
                Price = price.UnitSellingPrice!.Value,
                UnitDecimalPlaces = unit.DecimalPlaces
            })
            .Where(item => requestedLines.Select(line => line.ProductId).Distinct().Contains(item.Item.Id))
            .ToDictionaryAsync(item => item.Item.Id, cancellationToken);

        if (items.Count != requestedLines.Select(line => line.ProductId).Distinct().Count())
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["lines"] = ["One or more products are no longer available."]
            });

        var saleDate = DateOnly.FromDateTime(DateTime.UtcNow);
        var taxCodeIdsByProduct = items.Keys.ToDictionary(itemId => itemId, _ => Array.Empty<long>());
        if (store.Settings.TaxCalculationEnabled)
        {
            foreach (var item in items.Values)
            {
                taxCodeIdsByProduct[item.Item.Id] = await ResolveTaxCodeIdsAsync(
                    store.Company,
                    item.Item.TaxCategoryId,
                    destinationCountryCode,
                    destinationRegionCode,
                    saleDate,
                    cancellationToken);
            }
        }

        var validatedOptions = new Dictionary<CreateCommerceOrderLineRequest, IReadOnlyDictionary<string, string>>();
        var variantKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in requestedLines)
        {
            var item = items[line.ProductId];
            if (line.Quantity <= 0 || line.Quantity > 10_000 ||
                decimal.Round(line.Quantity, item.UnitDecimalPlaces) != line.Quantity)
                throw new CommerceOrderValidationException(new Dictionary<string, string[]>
                {
                    ["lines"] = [$"Enter a valid quantity for {item.Item.Name}."]
                });
            var selection = ValidateVariantSelection(line.VariantOptions, item.Item.VariantOptionsJson, item.Item.Name);
            validatedOptions.Add(line, selection);
            var selectionKey = $"{line.ProductId}:{JsonSerializer.Serialize(selection.OrderBy(pair => pair.Key), JsonOptions)}";
            if (!variantKeys.Add(selectionKey))
                throw new CommerceOrderValidationException(new Dictionary<string, string[]>
                {
                    ["lines"] = ["Choose each product and variant combination only once."]
                });
        }

        var lines = requestedLines.Select(line =>
        {
            var product = items[line.ProductId];
            return new CommerceOrderLineDto(
                line.ProductId,
                product.Item.Sku,
                product.Item.Name,
                line.Quantity,
                product.Price,
                product.Price * line.Quantity,
                validatedOptions[line]);
        }).ToArray();
        var subtotal = lines.Sum(line => line.Total);
        var coupon = FindCoupon(store.Settings, couponCode);
        var discountTotal = CalculateCouponDiscount(coupon, subtotal, store.Company.FunctionalCurrencyCode);
        await EnsureCouponUsageAvailableAsync(store, coupon, cancellationToken);
        var saleLines = BuildCheckoutSaleLines(
            requestedLines,
            lines,
            validatedOptions,
            taxCodeIdsByProduct,
            posSettings,
            deliveryMethod.Charge,
            subtotal);
        var quote = await billing.GetCommerceSaleQuoteAsync(
            store.Company.Id,
            new PosSaleQuoteRequest(
                customerPartyId,
                saleDate,
                store.Company.FunctionalCurrencyCode,
                1,
                saleLines,
                discountTotal > 0 ? "Fixed" : "None",
                discountTotal,
                pointsToRedeem),
            cancellationToken);

        return new PreparedCheckout(
            saleDate,
            posSettings,
            deliveryMethod,
            coupon,
            lines,
            subtotal,
            discountTotal,
            saleLines,
            quote);
    }

    private sealed record ResolvedStore(Company Company, CommerceStoreSettings Settings);

    private sealed record PreparedCheckout(
        DateOnly SaleDate,
        PosSettings PosSettings,
        CommerceDeliveryMethodDto DeliveryMethod,
        CommerceCouponDto? Coupon,
        IReadOnlyList<CommerceOrderLineDto> Lines,
        decimal Subtotal,
        decimal DiscountTotal,
        PosSaleLineRequest[] SaleLines,
        PosSaleQuoteDto Quote);

    private sealed record ValidatedCustomer(
        string Name,
        string Email,
        string Phone,
        string AddressLine1,
        string? AddressLine2,
        string City,
        string? Region,
        string? PostalCode,
        string CountryCode);
}
