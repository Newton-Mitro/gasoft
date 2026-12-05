using System.Reflection;
using System.Text.Json;
using Gasoft.Application.Abstractions;
using Gasoft.Application.Billing;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Payments;
using Gasoft.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;

namespace Gasoft.Infrastructure.Tests;

public sealed class SslCommerzPaymentServiceTests
{
    [Fact]
    public async Task ValidPaymentWithAmountMismatchRequiresReviewWithoutPostingSale()
    {
        await using var db = CreateContext();
        await SeedPaymentAsync(db);
        var billing = CreateBilling();
        var gateway = new GatewayStub(new SslCommerzValidationResult(
            "VALID", "SSL-TEST-1", "VALUE-1", "9.99", "BDT", "BDT", "10.00", 0));
        var service = CreateService(db, billing, gateway);

        var result = await service.HandleCallbackAsync(
            "success",
            CallbackForm("SSL-TEST-1", "VALUE-1"),
            CancellationToken.None);

        Assert.Equal("RequiresReview", result.Status);
        Assert.Equal(0, billing.CheckoutCount);
        var savedPayment = await db.PosGatewayPayments.SingleAsync();
        Assert.Equal("RequiresReview", savedPayment.Status);
        Assert.Equal("VALUE-1", savedPayment.GatewayTransactionId);
    }

    [Fact]
    public async Task VerifiedPaymentWithTransactionMismatchRequiresReviewWithoutPostingSale()
    {
        await using var db = CreateContext();
        await SeedPaymentAsync(db);
        var billing = CreateBilling();
        var gateway = new GatewayStub(new SslCommerzValidationResult(
            "VALID", "OTHER-TRANSACTION", "VALUE-1", "10.00", "BDT", "BDT", "10.00", 0));
        var service = CreateService(db, billing, gateway);

        var result = await service.HandleCallbackAsync(
            "success",
            CallbackForm("SSL-TEST-1", "VALUE-1"),
            CancellationToken.None);

        Assert.Equal("RequiresReview", result.Status);
        Assert.Equal(0, billing.CheckoutCount);
        Assert.Equal("RequiresReview", (await db.PosGatewayPayments.SingleAsync()).Status);
    }

    [Fact]
    public async Task DuplicateVerifiedCallbackPostsSaleOnlyOnce()
    {
        await using var db = CreateContext();
        await SeedPaymentAsync(db);
        var billing = CreateBilling();
        billing.Sale = CreateSale();
        var gateway = new GatewayStub(new SslCommerzValidationResult(
            "VALID", "SSL-TEST-1", "VALUE-1", "10.00", "BDT", "BDT", "10.00", 0));
        var service = CreateService(db, billing, gateway);

        var firstResult = await service.HandleCallbackAsync(
            "success",
            CallbackForm("SSL-TEST-1", "VALUE-1"),
            CancellationToken.None);
        var duplicateResult = await service.HandleCallbackAsync(
            "ipn",
            CallbackForm("SSL-TEST-1", "VALUE-1"),
            CancellationToken.None);
        var status = await service.GetStatusAsync(56, "SSL-TEST-1", CancellationToken.None);

        Assert.Equal("Completed", firstResult.Status);
        Assert.Equal("Completed", duplicateResult.Status);
        Assert.Equal(1, billing.CheckoutCount);
        Assert.Equal("Completed", status?.Status);
        Assert.Equal("POS-SSL-TEST-1", status?.Sale?.Invoice.InvoiceNumber);
    }

    [Fact]
    public async Task VerifiedPaymentThatCannotPostIsMarkedForReview()
    {
        await using var db = CreateContext();
        await SeedPaymentAsync(db);
        var billing = CreateBilling();
        billing.CheckoutFailure = new BillingValidationException(
            new Dictionary<string, string[]> { ["stock"] = ["Not available."] });
        var gateway = new GatewayStub(new SslCommerzValidationResult(
            "VALID", "SSL-TEST-1", "VALUE-1", "10.00", "BDT", "BDT", "10.00", 0));
        var service = CreateService(db, billing, gateway);

        var result = await service.HandleCallbackAsync(
            "success",
            CallbackForm("SSL-TEST-1", "VALUE-1"),
            CancellationToken.None);

        Assert.Equal("RequiresReview", result.Status);
        Assert.Equal("RequiresReview", (await db.PosGatewayPayments.SingleAsync()).Status);
        Assert.Equal(1, billing.CheckoutCount);
    }

    [Fact]
    public async Task RiskyVerifiedPaymentIsHeldForReview()
    {
        await using var db = CreateContext();
        await SeedPaymentAsync(db);
        var billing = CreateBilling();
        var gateway = new GatewayStub(new SslCommerzValidationResult(
            "VALID", "SSL-TEST-1", "VALUE-1", "10.00", "BDT", "BDT", "10.00", 1));
        var service = CreateService(db, billing, gateway);

        var result = await service.HandleCallbackAsync(
            "success",
            CallbackForm("SSL-TEST-1", "VALUE-1"),
            CancellationToken.None);

        Assert.Equal("RequiresReview", result.Status);
        Assert.Equal("VALUE-1", (await db.PosGatewayPayments.SingleAsync()).GatewayTransactionId);
        Assert.Equal(0, billing.CheckoutCount);
    }

    [Fact]
    public async Task PendingIpnDoesNotMarkPaymentFailed()
    {
        await using var db = CreateContext();
        await SeedPaymentAsync(db);
        var gateway = new GatewayStub(new SslCommerzValidationResult(
            "VALID", "unused", "unused", "10.00", "BDT", "BDT", "10.00", 0));
        var service = CreateService(db, CreateBilling(), gateway);

        var result = await service.HandleCallbackAsync(
            "ipn",
            new Dictionary<string, string?> { ["tran_id"] = "SSL-TEST-1", ["status"] = "PENDING" },
            CancellationToken.None);

        Assert.Equal("Initiated", result.Status);
        Assert.Equal(0, gateway.ValidationCount);
        Assert.Equal("Initiated", (await db.PosGatewayPayments.SingleAsync()).Status);
    }

    [Fact]
    public async Task VerifiedCommercePaymentWaitsForFulfillmentAndReturnsToOrderStatus()
    {
        await using var db = CreateContext();
        await SeedCommercePaymentAsync(db);
        var billing = CreateBilling();
        var gateway = new GatewayStub(new SslCommerzValidationResult(
            "VALID", "SSL-TEST-1", "VALUE-1", "10.00", "BDT", "BDT", "10.00", 0));
        var service = CreateService(db, billing, gateway, new SslCommerzOptions
        {
            CommerceReturnUrl = "https://shop.example.test"
        });

        var result = await service.HandleCallbackAsync(
            "success",
            CallbackForm("SSL-TEST-1", "VALUE-1"),
            CancellationToken.None);

        var order = await db.CommerceOrders.SingleAsync();
        Assert.Equal("Completed", result.Status);
        Assert.Equal(
            "https://shop.example.test/shop/acme/order/EC-ORDER-1?payment=Completed",
            result.RedirectUrl);
        Assert.Equal("Confirmed", order.Status);
        Assert.Equal("Paid", order.PaymentStatus);
        Assert.Equal(0, billing.CheckoutCount);
    }

    [Fact]
    public async Task CommerceCallbackGatewayErrorReturnsCustomerToPendingOrderStatus()
    {
        await using var db = CreateContext();
        await SeedCommercePaymentAsync(db);
        var gateway = new GatewayStub(new SslCommerzValidationResult(
            "VALID", "unused", "unused", "10.00", "BDT", "BDT", "10.00", 0))
        {
            ValidationFailure = new SslCommerzGatewayException("Gateway temporarily unavailable.")
        };
        var service = CreateService(db, CreateBilling(), gateway, new SslCommerzOptions
        {
            CommerceReturnUrl = "https://shop.example.test"
        });

        var result = await service.HandleCallbackAsync(
            "success",
            CallbackForm("SSL-TEST-1", "VALUE-1"),
            CancellationToken.None);

        Assert.Equal("Initiated", result.Status);
        Assert.Equal(
            "https://shop.example.test/shop/acme/order/EC-ORDER-1?payment=Initiated",
            result.RedirectUrl);
    }

    [Fact]
    public async Task StartUsesServerQuoteAndConfiguredCardSettlementAccount()
    {
        await using var db = CreateContext();
        var party = await SeedCustomerAndSettingsAsync(db);
        var billing = CreateBilling();
        billing.Quote = new PosSaleQuoteDto(10, 0, 10, 0, 10, 0, 0, 0, 10, 0);
        var gateway = new GatewayStub(new SslCommerzValidationResult(
            "VALID", "unused", "unused", "10.00", "BDT", "BDT", "10.00", 0));
        gateway.GatewayUrl = "https://sandbox.sslcommerz.com/gwprocess/v4/gw.php?Q=test";
        var service = CreateService(db, billing, gateway, new SslCommerzOptions
        {
            StoreId = "sandbox-store",
            StorePassword = "sandbox-secret",
            Sandbox = true,
            CallbackBaseUrl = "https://api.example.test",
            PosReturnUrl = "https://pos.example.test"
        });

        var result = await service.StartAsync(
            56,
            new StartSslCommerzPaymentRequest(
                CreateCheckoutRequest() with
                {
                    PartyId = party.Id,
                    CurrencyCode = "BDT",
                    Tenders = [new PosPaymentTenderRequest("Cash", 10, 999)]
                },
                new SslCommerzCustomerDetails(
                    "customer@example.test",
                    "01712345678",
                    "1 Main Street",
                    "Dhaka",
                    "1000",
                    "Bangladesh")),
            CancellationToken.None);

        var savedRequest = JsonSerializer.Deserialize<CheckoutPosSaleRequest>(
            (await db.PosGatewayPayments.SingleAsync()).CheckoutRequestJson,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("The saved checkout request could not be deserialized.");
        var savedTender = Assert.Single(savedRequest.Tenders ?? []);
        Assert.Equal(gateway.GatewayUrl, result.GatewayUrl);
        Assert.Equal("Card", savedTender.Method);
        Assert.Equal(114L, savedTender.SettlementAccountId);
        Assert.Equal("BDT", savedRequest.CurrencyCode);
        Assert.Equal(result.TransactionId, gateway.Initiation?.TransactionId);
        Assert.Equal("customer@example.test", gateway.Initiation?.Customer.Email);
    }

    [Fact]
    public async Task CommerceOrderPaymentValidatesTheAmountDueAfterLoyaltyRedemption()
    {
        await using var db = CreateContext();
        var party = await SeedCustomerAndSettingsAsync(db);
        var billing = CreateBilling();
        billing.Quote = new PosSaleQuoteDto(20, 0, 20, 0, 20, 200, 100, 1, 19, 19);
        db.CommerceOrders.Add(new CommerceOrder
        {
            Id = 88,
            TenantId = 12,
            CompanyId = 56,
            PartyId = party.Id,
            StoreSlug = "acme",
            OrderNumber = "EC-SSL-LOYALTY",
            Status = "PendingPayment",
            PaymentMethod = "SslCommerz",
            PaymentStatus = "Initiated",
            DeliveryMethod = "Standard delivery",
            CustomerName = "Test Customer",
            CustomerEmail = "customer@example.test",
            CustomerPhone = "01712345678",
            AddressLine1 = "1 Main Street",
            City = "Dhaka",
            CountryCode = "BD",
            CurrencyCode = "BDT",
            Subtotal = 20,
            TaxTotal = 0,
            GrandTotal = 19,
            LinesJson = "[]",
            CheckoutRequestJson = "{}",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        var gateway = new GatewayStub(new SslCommerzValidationResult(
            "VALID", "unused", "unused", "19.00", "BDT", "BDT", "19.00", 0));
        gateway.GatewayUrl = "https://sandbox.sslcommerz.com/gwprocess/v4/gw.php?Q=test";
        var service = CreateService(db, billing, gateway, new SslCommerzOptions
        {
            StoreId = "sandbox-store",
            StorePassword = "sandbox-secret",
            Sandbox = true,
            CallbackBaseUrl = "https://api.example.test",
            PosReturnUrl = "https://pos.example.test"
        });
        var sale = CreateCheckoutRequest() with
        {
            PartyId = party.Id,
            CurrencyCode = "BDT",
            PointsToRedeem = 100
        };

        await service.StartCommerceOrderAsync(
            56,
            88,
            new StartSslCommerzPaymentRequest(
                sale,
                new SslCommerzCustomerDetails(
                    "customer@example.test",
                    "01712345678",
                    "1 Main Street",
                    "Dhaka",
                    "1000",
                    "Bangladesh")),
            CancellationToken.None);

        Assert.Equal(19m, gateway.Initiation?.Amount);
        Assert.Equal(19m, (await db.PosGatewayPayments.SingleAsync()).Amount);
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(12, 34));
    }

    private static async Task SeedPaymentAsync(AppDbContext db)
    {
        db.PosGatewayPayments.Add(new PosGatewayPayment
        {
            TenantId = 12,
            CompanyId = 56,
            UserId = 34,
            TransactionId = "SSL-TEST-1",
            Status = "Initiated",
            CurrencyCode = "BDT",
            Amount = 10,
            CheckoutRequestJson = JsonSerializer.Serialize(CreateCheckoutRequest()),
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private static async Task SeedCommercePaymentAsync(AppDbContext db)
    {
        db.CommerceOrders.Add(new CommerceOrder
        {
            Id = 88,
            TenantId = 12,
            CompanyId = 56,
            PartyId = 1,
            StoreSlug = "acme",
            OrderNumber = "EC-ORDER-1",
            Status = "PendingPayment",
            PaymentMethod = "SslCommerz",
            PaymentStatus = "Initiated",
            DeliveryMethod = "Standard delivery",
            CustomerName = "Test Customer",
            CustomerEmail = "customer@example.test",
            CustomerPhone = "01712345678",
            AddressLine1 = "1 Main Street",
            City = "Dhaka",
            CountryCode = "BD",
            CurrencyCode = "BDT",
            Subtotal = 10,
            TaxTotal = 0,
            GrandTotal = 10,
            LinesJson = "[]",
            CheckoutRequestJson = "{}",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        db.PosGatewayPayments.Add(new PosGatewayPayment
        {
            TenantId = 12,
            CompanyId = 56,
            EcommerceOrderId = 88,
            UserId = 0,
            TransactionId = "SSL-TEST-1",
            Status = "Initiated",
            CurrencyCode = "BDT",
            Amount = 10,
            CheckoutRequestJson = JsonSerializer.Serialize(CreateCheckoutRequest()),
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private static async Task<Party> SeedCustomerAndSettingsAsync(AppDbContext db)
    {
        var party = new Party
        {
            TenantId = 12,
            PartyNo = "CUST-1",
            DisplayName = "Test Customer",
            IsCustomer = true
        };
        db.Parties.Add(party);
        db.PosSettings.Add(new PosSettings
        {
            TenantId = 12,
            CompanyId = 56,
            WarehouseId = 1,
            JournalId = 1,
            AccountingPeriodId = 1,
            RevenueAccountId = 1,
            ReceivableAccountId = 1,
            SettlementAccountId = 113,
            CardSettlementAccountId = 114,
            InventoryAccountId = 1,
            CostOfGoodsSoldAccountId = 1
        });
        await db.SaveChangesAsync();
        return party;
    }

    private static SslCommerzPaymentService CreateService(
        AppDbContext db,
        TestBillingServiceProxy billing,
        GatewayStub gateway,
        SslCommerzOptions? options = null) =>
        new(
            db,
            billing.Service,
            new CurrentTenantStub(12, 34),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
            gateway,
            Options.Create(options ?? new SslCommerzOptions()));

    private static TestBillingServiceProxy CreateBilling()
    {
        var service = DispatchProxy.Create<IBillingService, TestBillingServiceProxy>();
        var proxy = (TestBillingServiceProxy)(object)service;
        proxy.Service = service;
        return proxy;
    }

    private static CheckoutPosSaleRequest CreateCheckoutRequest() =>
        new(
            1,
            "POS-SSL-TEST-1",
            "SSL-SSL-TEST-1",
            new DateOnly(2026, 11, 30),
            "BDT",
            1,
            [],
            1,
            1,
            1,
            1,
            [],
            1,
            1,
            1);

    private static PosSaleDto CreateSale()
    {
        var date = new DateOnly(2026, 11, 30);
        var invoice = new InvoiceDto(
            1, 56, 1, null, "POS-SSL-TEST-1", date, date, "BDT", 1,
            10, 0, 10, 0, 0, 0, "Posted", []);
        var payment = new PaymentDto(
            1, 56, 1, 1, "SSL-SSL-TEST-1", "Receive", date, "BDT", 1, 10, 0, "Posted", "Card");
        return new PosSaleDto(invoice, payment, [payment], 0, 0, 0, 0, 0);
    }

    private static IReadOnlyDictionary<string, string?> CallbackForm(string transactionId, string valueId) =>
        new Dictionary<string, string?>
        {
            ["tran_id"] = transactionId,
            ["val_id"] = valueId,
            ["status"] = "VALID"
        };

    private sealed class GatewayStub(SslCommerzValidationResult validation) : ISslCommerzGatewayClient
    {
        public string GatewayUrl { get; set; } = "";
        public Exception? ValidationFailure { get; set; }
        public SslCommerzInitiationRequest? Initiation { get; private set; }
        public int ValidationCount { get; private set; }

        public Task<string> InitiateAsync(
            SslCommerzInitiationRequest request,
            CancellationToken cancellationToken)
        {
            Initiation = request;
            return Task.FromResult(GatewayUrl);
        }

        public Task<SslCommerzValidationResult> ValidateAsync(
            string valueId,
            CancellationToken cancellationToken)
        {
            ValidationCount++;
            if (ValidationFailure is not null)
                throw ValidationFailure;
            return Task.FromResult(validation);
        }
    }

    public class TestBillingServiceProxy : DispatchProxy
    {
        public IBillingService Service { get; set; } = null!;
        public PosSaleDto? Sale { get; set; }
        public PosSaleQuoteDto? Quote { get; set; }
        public Exception? CheckoutFailure { get; set; }
        public int CheckoutCount { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(IBillingService.CheckoutPosSaleAsync))
            {
                CheckoutCount++;
                if (CheckoutFailure is not null)
                    throw CheckoutFailure;
                return Task.FromResult(Sale
                    ?? throw new InvalidOperationException("The billing test result was not configured."));
            }
            if (targetMethod?.Name == nameof(IBillingService.GetPosSaleQuoteAsync))
                return Task.FromResult(Quote
                    ?? throw new InvalidOperationException("The quote test result was not configured."));
            if (targetMethod?.Name == nameof(IBillingService.GetCommerceSaleQuoteAsync))
                return Task.FromResult(Quote
                    ?? throw new InvalidOperationException("The commerce quote test result was not configured."));
            throw new NotSupportedException($"Unexpected billing method: {targetMethod?.Name}");
        }

    }

    private sealed class CurrentTenantStub(long? tenantId, long? userId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId { get; } = userId;
    }
}
