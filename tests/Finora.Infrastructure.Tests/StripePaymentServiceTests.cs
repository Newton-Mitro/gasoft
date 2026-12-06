using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Finora.Application.Abstractions;
using Finora.Application.Billing;
using Finora.Domain.Entities;
using Finora.Infrastructure.Payments;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure.Tests;

public sealed class StripePaymentServiceTests
{
    [Fact]
    public async Task StartUsesCurrencyMinorUnitsAndCardSettlementAccount()
    {
        await using var db = CreateContext();
        var (party, billing) = await SeedPosStripeCheckoutAsync(db, 10.50m);
        var gateway = new StripeGatewayStub();
        var service = CreateService(db, billing, gateway);
        var request = new StartStripePaymentRequest(
            CreateCheckoutRequest() with { PartyId = party.Id, CurrencyCode = "CAD" },
            10.50m,
            "customer@example.test");

        var result = await service.StartAsync(56, request, CancellationToken.None);

        Assert.Equal(gateway.Session.Url, result.GatewayUrl);
        Assert.Equal(1050, gateway.CreatedRequest?.AmountMinor);
        Assert.Equal("CAD", gateway.CreatedRequest?.CurrencyCode);
        Assert.Equal("customer@example.test", gateway.CreatedRequest?.CustomerEmail);
        var payment = await db.PosGatewayPayments.SingleAsync();
        Assert.Equal("Stripe", payment.GatewayProvider);
        Assert.Equal(10.50m, payment.Amount);
        var checkout = JsonSerializer.Deserialize<CheckoutPosSaleRequest>(
            payment.CheckoutRequestJson,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var tender = Assert.Single(checkout?.Tenders ?? []);
        Assert.Equal("Card", tender.Method);
        Assert.Equal(114, tender.SettlementAccountId);
    }

    [Fact]
    public async Task CommerceOrderPaymentValidatesTheAmountDueAfterLoyaltyRedemption()
    {
        await using var db = CreateContext();
        var (party, billing) = await SeedPosStripeCheckoutAsync(db, 19m);
        billing.Quote = new PosSaleQuoteDto(20, 0, 20, 0, 20, 200, 100, 1, 19, 19);
        db.CommerceOrders.Add(new CommerceOrder
        {
            Id = 88,
            TenantId = 12,
            CompanyId = 56,
            PartyId = party.Id,
            StoreSlug = "acme",
            OrderNumber = "EC-STRIPE-LOYALTY",
            Status = "PendingPayment",
            PaymentMethod = "Stripe",
            PaymentStatus = "Initiated",
            DeliveryMethod = "Standard delivery",
            CustomerName = "Test Customer",
            CustomerEmail = "customer@example.test",
            CustomerPhone = "5551234567",
            AddressLine1 = "1 Main Street",
            City = "Toronto",
            CountryCode = "CA",
            CurrencyCode = "CAD",
            Subtotal = 20,
            TaxTotal = 0,
            GrandTotal = 19,
            LinesJson = "[]",
            CheckoutRequestJson = "{}",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var gateway = new StripeGatewayStub();
        var service = CreateService(db, billing, gateway);
        var sale = CreateCheckoutRequest() with
        {
            PartyId = party.Id,
            CurrencyCode = "CAD",
            PointsToRedeem = 100
        };

        await service.StartCommerceOrderAsync(
            56,
            88,
            new StartStripePaymentRequest(sale, 19m, "customer@example.test"),
            CancellationToken.None);

        Assert.Equal(1900, gateway.CreatedRequest?.AmountMinor);
        Assert.Equal(19m, (await db.PosGatewayPayments.SingleAsync()).Amount);
    }

    [Fact]
    public async Task StartChargesOnlyStripePortionAndPreservesCashTender()
    {
        await using var db = CreateContext();
        var (party, billing) = await SeedPosStripeCheckoutAsync(db, 10.50m);
        var gateway = new StripeGatewayStub();
        var service = CreateService(db, billing, gateway);
        var sale = CreateCheckoutRequest() with
        {
            PartyId = party.Id,
            CurrencyCode = "CAD",
            Tenders = [new PosPaymentTenderRequest("Cash", 6m, 113)]
        };

        await service.StartAsync(
            56,
            new StartStripePaymentRequest(sale, 4.50m),
            CancellationToken.None);

        Assert.Equal(450, gateway.CreatedRequest?.AmountMinor);
        var payment = await db.PosGatewayPayments.SingleAsync();
        Assert.Equal(4.50m, payment.Amount);
        var checkout = JsonSerializer.Deserialize<CheckoutPosSaleRequest>(
            payment.CheckoutRequestJson,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(
            [new PosPaymentTenderRequest("Cash", 6m, 113), new PosPaymentTenderRequest("Card", 4.50m, 114)],
            checkout?.Tenders);
    }

    [Fact]
    public async Task StartRejectsStripeAndManualTenderAmountsThatDoNotMatchQuote()
    {
        await using var db = CreateContext();
        var (party, billing) = await SeedPosStripeCheckoutAsync(db, 10.50m);
        var gateway = new StripeGatewayStub();
        var service = CreateService(db, billing, gateway);
        var sale = CreateCheckoutRequest() with
        {
            PartyId = party.Id,
            CurrencyCode = "CAD",
            Tenders = [new PosPaymentTenderRequest("Cash", 6m, 113)]
        };

        var exception = await Assert.ThrowsAsync<StripePaymentValidationException>(() =>
            service.StartAsync(
                56,
                new StartStripePaymentRequest(sale, 4.49m),
                CancellationToken.None));

        Assert.Contains("sale.tenders", exception.Errors.Keys);
        Assert.Empty(db.PosGatewayPayments);
        Assert.Null(gateway.CreatedRequest);
    }

    [Fact]
    public async Task SignedPaidWebhookCompletesPosSaleOnlyOnce()
    {
        await using var db = CreateContext();
        await SeedStripePaymentAsync(db);
        var billing = CreateBilling();
        billing.Sale = CreateSale();
        var service = CreateService(db, billing, new StripeGatewayStub(), new StripeOptions
        {
            WebhookSecret = "whsec_test"
        });
        var payload = PaidSessionPayload("STRIPE-TEST-1", "cs_test_123", 1000, "cad");
        var signature = Sign(payload, "whsec_test");

        await service.HandleWebhookAsync(payload, signature, CancellationToken.None);
        await service.HandleWebhookAsync(payload, signature, CancellationToken.None);

        var payment = await db.PosGatewayPayments.SingleAsync();
        Assert.Equal("Completed", payment.Status);
        Assert.Equal("cs_test_123", payment.GatewayTransactionId);
        Assert.Equal(1, billing.CheckoutCount);
    }

    [Fact]
    public async Task SignedWebhookWithAmountMismatchRequiresReview()
    {
        await using var db = CreateContext();
        await SeedStripePaymentAsync(db);
        var billing = CreateBilling();
        var service = CreateService(db, billing, new StripeGatewayStub(), new StripeOptions
        {
            WebhookSecret = "whsec_test"
        });
        var payload = PaidSessionPayload("STRIPE-TEST-1", "cs_test_123", 999, "cad");

        await service.HandleWebhookAsync(payload, Sign(payload, "whsec_test"), CancellationToken.None);

        Assert.Equal("RequiresReview", (await db.PosGatewayPayments.SingleAsync()).Status);
        Assert.Equal(0, billing.CheckoutCount);
    }

    [Fact]
    public async Task SignedCommerceWebhookMarksOrderPaidWithoutPostingSale()
    {
        await using var db = CreateContext();
        await SeedStripeCommercePaymentAsync(db);
        var billing = CreateBilling();
        var service = CreateService(db, billing, new StripeGatewayStub(), new StripeOptions
        {
            WebhookSecret = "whsec_test"
        });
        var payload = PaidSessionPayload("STRIPE-COMMERCE-1", "cs_test_commerce", 1000, "cad");

        await service.HandleWebhookAsync(payload, Sign(payload, "whsec_test"), CancellationToken.None);

        var order = await db.CommerceOrders.SingleAsync();
        Assert.Equal("Confirmed", order.Status);
        Assert.Equal("Paid", order.PaymentStatus);
        Assert.Equal(0, billing.CheckoutCount);
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(12, 34));
    }

    private static async Task SeedStripePaymentAsync(AppDbContext db)
    {
        db.Currencies.Add(new Currency { Code = "CAD", Name = "Canadian Dollar", DecimalPlaces = 2 });
        db.PosGatewayPayments.Add(new PosGatewayPayment
        {
            TenantId = 12,
            CompanyId = 56,
            UserId = 34,
            TransactionId = "STRIPE-TEST-1",
            GatewayProvider = "Stripe",
            Status = "Initiated",
            CurrencyCode = "CAD",
            Amount = 10,
            GatewayTransactionId = "cs_test_123",
            CheckoutRequestJson = JsonSerializer.Serialize(CreateCheckoutRequest()),
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private static async Task SeedStripeCommercePaymentAsync(AppDbContext db)
    {
        db.Currencies.Add(new Currency { Code = "CAD", Name = "Canadian Dollar", DecimalPlaces = 2 });
        db.CommerceOrders.Add(new CommerceOrder
        {
            Id = 88,
            TenantId = 12,
            CompanyId = 56,
            PartyId = 1,
            StoreSlug = "acme",
            OrderNumber = "EC-STRIPE-1",
            Status = "PendingPayment",
            PaymentMethod = "Stripe",
            PaymentStatus = "Initiated",
            DeliveryMethod = "Standard delivery",
            CustomerName = "Test Customer",
            CustomerEmail = "customer@example.test",
            CustomerPhone = "5551234567",
            AddressLine1 = "1 Main Street",
            City = "Toronto",
            CountryCode = "CA",
            CurrencyCode = "CAD",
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
            TransactionId = "STRIPE-COMMERCE-1",
            GatewayProvider = "Stripe",
            Status = "Initiated",
            CurrencyCode = "CAD",
            Amount = 10,
            GatewayTransactionId = "cs_test_commerce",
            CheckoutRequestJson = JsonSerializer.Serialize(CreateCheckoutRequest()),
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private static async Task<(Party Party, TestBillingServiceProxy Billing)> SeedPosStripeCheckoutAsync(
        AppDbContext db,
        decimal amountDue)
    {
        var party = new Party
        {
            TenantId = 12,
            PartyNo = "CUST-1",
            DisplayName = "Test Customer",
            IsCustomer = true
        };
        db.Parties.Add(party);
        db.Currencies.Add(new Currency { Code = "CAD", Name = "Canadian Dollar", DecimalPlaces = 2 });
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

        var billing = CreateBilling();
        billing.Quote = new PosSaleQuoteDto(amountDue, 0, amountDue, 0, amountDue, 0, 0, 0, amountDue, 0);
        return (party, billing);
    }

    private static StripePaymentService CreateService(
        AppDbContext db,
        TestBillingServiceProxy billing,
        StripeGatewayStub gateway,
        StripeOptions? options = null) =>
        new(
            db,
            billing.Service,
            new CurrentTenantStub(12, 34),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
            gateway,
            Options.Create(options ?? new StripeOptions
            {
                SecretKey = "sk_test",
                WebhookSecret = "whsec_test",
                ApiBaseUrl = "http://localhost:5035",
                PosReturnUrl = "http://localhost:14300",
                CommerceReturnUrl = "http://localhost:14301"
            }),
            NullLogger<StripePaymentService>.Instance);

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
            "POS-STRIPE-TEST",
            "STR-PAY-TEST",
            new DateOnly(2026, 11, 30),
            "CAD",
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
            1, 56, 1, null, "POS-STRIPE-TEST", date, date, "CAD", 1,
            10, 0, 10, 0, 0, 0, "Posted", []);
        var payment = new PaymentDto(
            1, 56, 1, 1, "STR-PAY-TEST", "Receive", date, "CAD", 1, 10, 0, "Posted", "Card");
        return new PosSaleDto(invoice, payment, [payment], 0, 0, 0, 0, 0);
    }

    private static string PaidSessionPayload(
        string transactionId,
        string sessionId,
        long amountMinor,
        string currency) =>
        JsonSerializer.Serialize(new
        {
            type = "checkout.session.completed",
            data = new
            {
                @object = new
                {
                    id = sessionId,
                    status = "complete",
                    payment_status = "paid",
                    mode = "payment",
                    currency,
                    amount_total = amountMinor,
                    metadata = new { transaction_id = transactionId }
                }
            }
        });

    private static string Sign(string payload, string secret)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signedPayload = $"{timestamp}.{payload}";
        var signature = Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes(signedPayload))).ToLowerInvariant();
        return $"t={timestamp},v1={signature}";
    }

    private sealed class StripeGatewayStub : IStripeCheckoutGatewayClient
    {
        public StripeCheckoutSession Session { get; } = new(
            "cs_test_123",
            "https://checkout.stripe.test/session",
            "open",
            "unpaid",
            "payment",
            "cad",
            1050,
            new Dictionary<string, string>());
        public StripeCheckoutSessionRequest? CreatedRequest { get; private set; }

        public Task<StripeCheckoutSession> CreateSessionAsync(
            StripeCheckoutSessionRequest request,
            CancellationToken cancellationToken)
        {
            CreatedRequest = request;
            return Task.FromResult(Session with
            {
                Metadata = new Dictionary<string, string> { ["transaction_id"] = request.TransactionId }
            });
        }

        public Task<StripeCheckoutSession> GetSessionAsync(
            string sessionId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Session with { Id = sessionId });

        public Task<StripeCheckoutSession> ExpireSessionAsync(
            string sessionId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Session with { Id = sessionId, Status = "expired" });
    }

    public class TestBillingServiceProxy : DispatchProxy
    {
        public IBillingService Service { get; set; } = null!;
        public PosSaleDto? Sale { get; set; }
        public PosSaleQuoteDto? Quote { get; set; }
        public int CheckoutCount { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(IBillingService.CheckoutPosSaleAsync))
            {
                CheckoutCount++;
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
