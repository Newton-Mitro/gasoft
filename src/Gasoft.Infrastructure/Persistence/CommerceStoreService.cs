using System.Globalization;
using System.Net.Mail;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Gasoft.Application.Abstractions;
using Gasoft.Application.Billing;
using Gasoft.Application.Common;
using Gasoft.Application.Ecommerce;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Payments;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Gasoft.Infrastructure.Persistence;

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
    private const string AwaitingPayment = "AwaitingPayment";
    private const string AwaitingFulfillment = "AwaitingFulfillment";
    private const string Fulfilled = "Fulfilled";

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
                false)
            : ToSettingsDto(company, settings);
    }

    public async Task<CommerceStoreSettingsDto?> SaveSettingsAsync(
        long companyId,
        UpdateCommerceStoreSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var company = await db.Companies.SingleOrDefaultAsync(item => item.Id == companyId, cancellationToken);
        if (company is null) return null;

        var slug = NormalizeSlug(request.StoreSlug);
        var errors = new Dictionary<string, string[]>();
        if (slug.Length is 0 or > 80 || !SlugPattern.IsMatch(slug))
            errors["storeSlug"] = ["Use 1–80 lowercase letters or digits separated by single hyphens."];
        if (!request.CashOnDeliveryEnabled && !request.SslCommerzEnabled && !request.StripeEnabled)
            errors["paymentMethods"] = ["Enable at least one checkout payment method."];
        if (request.SslCommerzEnabled && company.FunctionalCurrencyCode != "BDT")
            errors["sslCommerzEnabled"] = ["SSLCOMMERZ currently supports stores with BDT functional currency."];
        if (request.IsEnabled &&
            !await db.PosSettings.AnyAsync(item => item.CompanyId == companyId, cancellationToken))
            errors["isEnabled"] = ["Complete POS setup in Gasoft before publishing this store."];
        if (errors.Count != 0) throw new CommerceStoreSettingsValidationException(errors);

        var settings = await db.CommerceStoreSettings
            .SingleOrDefaultAsync(item => item.CompanyId == companyId, cancellationToken);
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
                0m))
            .ToListAsync(cancellationToken);

        var popularityWindowStart = DateTimeOffset.UtcNow.AddDays(-90);
        var acceptedOrderLines = await db.CommerceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(order =>
                order.TenantId == store.Company.TenantId &&
                order.CompanyId == store.Company.Id &&
                order.StoreSlug == store.Settings.StoreSlug &&
                order.CreatedAt >= popularityWindowStart &&
                (order.Status == AwaitingFulfillment || order.Status == Fulfilled))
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
                : $"/api/v1/public/stores/{Uri.EscapeDataString(store.Settings.StoreSlug)}/logo?v={Uri.EscapeDataString(store.Company.LogoUrl)}");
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
        CancellationToken cancellationToken)
    {
        var store = await ResolveStoreAsync(storeSlug, cancellationToken)
            ?? throw new CommerceStoreNotFoundException("This store is unavailable.");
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
            .Where(item => requestedLines.Select(line => line.ProductId).Contains(item.Item.Id))
            .ToDictionaryAsync(item => item.Item.Id, cancellationToken);

        if (items.Count != requestedLines.Count)
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["lines"] = ["One or more products are no longer available."]
            });
        foreach (var line in requestedLines)
        {
            var item = items[line.ProductId];
            if (line.Quantity <= 0 || line.Quantity > 10_000 ||
                decimal.Round(line.Quantity, item.UnitDecimalPlaces) != line.Quantity)
                throw new CommerceOrderValidationException(new Dictionary<string, string[]>
                {
                    ["lines"] = [$"Enter a valid quantity for {item.Item.Name}."]
                });
        }

        await using var transaction = db.Database.IsNpgsql()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var customer = await db.Parties.FirstOrDefaultAsync(
            party => party.IsCustomer && party.Email != null &&
                     party.Email.ToLower() == fields.Email.ToLower(),
            cancellationToken);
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

        var saleLines = requestedLines.Select(line =>
        {
            var product = items[line.ProductId];
            return new PosSaleLineRequest(
                product.Item.Id,
                product.Item.Name,
                posSettings.RevenueAccountId,
                posSettings.TaxCodeId,
                line.Quantity,
                product.Price);
        }).ToArray();
        var saleDate = DateOnly.FromDateTime(DateTime.UtcNow);
        var quote = await billing.GetPosSaleQuoteAsync(
            store.Company.Id,
            new PosSaleQuoteRequest(
                customer.Id,
                saleDate,
                store.Company.FunctionalCurrencyCode,
                1,
                saleLines,
                "None",
                0,
                0),
            cancellationToken);

        var orderNumber = $"EC-{Guid.NewGuid():N}".ToUpperInvariant();
        var settlementAccountId = paymentMethod is "SslCommerz" or "Stripe"
            ? posSettings.CardSettlementAccountId ?? posSettings.SettlementAccountId
            : posSettings.SettlementAccountId;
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
            posSettings.TaxCodeId.HasValue && posSettings.TaxAccountId.HasValue
                ? [new TaxAccountMapping(posSettings.TaxCodeId.Value, posSettings.TaxAccountId.Value)]
                : [],
            settlementAccountId,
            posSettings.InventoryAccountId,
            posSettings.CostOfGoodsSoldAccountId,
            LoyaltyLiabilityAccountId: posSettings.LoyaltyLiabilityAccountId ?? 0,
            LoyaltyExpenseAccountId: posSettings.LoyaltyExpenseAccountId ?? 0,
            ApplyLoyaltyRewards: false);
        var lineDtos = requestedLines.Select(line =>
        {
            var product = items[line.ProductId];
            return new CommerceOrderLineDto(
                line.ProductId,
                product.Item.Sku,
                product.Item.Name,
                line.Quantity,
                product.Price,
                product.Price * line.Quantity);
        }).ToArray();
        var now = DateTimeOffset.UtcNow;
        var order = new CommerceOrder
        {
            TenantId = store.Company.TenantId,
            CompanyId = store.Company.Id,
            PartyId = customer.Id,
            StoreSlug = store.Settings.StoreSlug,
            OrderNumber = orderNumber,
            Status = paymentMethod is "SslCommerz" or "Stripe" ? AwaitingPayment : AwaitingFulfillment,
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
            Subtotal = quote.Subtotal,
            TaxTotal = quote.TaxTotal,
            GrandTotal = quote.GrandTotal,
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
        if (order.Status != AwaitingFulfillment)
            throw new CommerceOrderConflictException("Only orders awaiting fulfillment can be fulfilled.");
        if (order.PaymentMethod == "CashOnDelivery" && !request.PaymentReceived)
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["paymentReceived"] = ["Confirm that payment was collected before fulfilling a cash-on-delivery order."]
            });
        if ((order.PaymentMethod is "SslCommerz" or "Stripe") && order.PaymentStatus != "Paid")
            throw new CommerceOrderConflictException("The online payment must be verified before fulfillment.");

        var checkout = JsonSerializer.Deserialize<CheckoutPosSaleRequest>(order.CheckoutRequestJson, JsonOptions)
            ?? throw new InvalidOperationException("The saved commerce checkout request is invalid.");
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
        var result = await billing.CheckoutPosSaleAsync(companyId, sale, cancellationToken);
        order.SalesInvoiceId = result.Invoice.Id;
        order.Status = Fulfilled;
        order.PaymentStatus = "Paid";
        order.FulfilledAt = DateTimeOffset.UtcNow;
        order.UpdatedAt = DateTimeOffset.UtcNow;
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
        var postalCode = Optional(request.PostalCode, 20, "postalCode", errors);
        if (errors.Count != 0) throw new CommerceOrderValidationException(errors);
        return new ValidatedCustomer(name, email, phone, line1, line2, city, region, postalCode, country);
    }

    private static IReadOnlyList<CreateCommerceOrderLineRequest> ValidateLines(
        IReadOnlyList<CreateCommerceOrderLineRequest>? lines)
    {
        if (lines is null || lines.Count is < 1 or > 50)
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["lines"] = ["An order must contain between 1 and 50 product lines."]
            });
        if (lines.Any(line => line.ProductId <= 0 || line.Quantity <= 0) ||
            lines.Select(line => line.ProductId).Distinct().Count() != lines.Count)
            throw new CommerceOrderValidationException(new Dictionary<string, string[]>
            {
                ["lines"] = ["Choose valid products and include each product only once."]
            });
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
            settings.StripeEnabled);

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
            order.TaxTotal,
            order.GrandTotal,
            lines,
            gatewayUrl);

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
            order.GrandTotal,
            order.CreatedAt,
            order.FulfilledAt,
            order.SalesInvoiceId,
            DeserializeLines(order.LinesJson));

    private static IReadOnlyList<CommerceOrderLineDto> DeserializeLines(string json) =>
        JsonSerializer.Deserialize<List<CommerceOrderLineDto>>(json, JsonOptions)
        ?? throw new InvalidOperationException("The saved commerce order lines are invalid.");

    private sealed record ResolvedStore(Company Company, CommerceStoreSettings Settings);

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
