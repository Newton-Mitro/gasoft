using System.Security.Claims;
using Finora.Application.Abstractions;
using Finora.Application.Billing;
using Finora.Application.Licensing;
using Finora.Domain.Entities;
using Finora.Infrastructure.Authentication;
using Finora.Infrastructure.Payments;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure.Tests;

public sealed class TenantLicensePurchaseServiceTests
{
    [Fact]
    public async Task ValidatedPaymentActivatesThePlanAndDuplicateCallbackDoesNotRenewTwice()
    {
        await using var db = CreateContext();
        await SeedAsync(db);
        var gateway = new FakeGateway();
        var httpContext = new DefaultHttpContext();
        var service = CreateService(db, gateway, httpContext);
        var request = new StartTenantLicensePaymentRequest(
            "STARTER",
            "Monthly",
            "Workspace Owner",
            new SslCommerzCustomerDetails(
                "owner@example.com",
                "01700000000",
                "1 Main Street",
                "Dhaka",
                "1000",
                "Bangladesh"));

        var started = await service.StartAsync(12, 34, request, CancellationToken.None);
        gateway.Validation = new SslCommerzValidationResult(
            "VALID",
            started.TransactionId,
            "gateway-id",
            "12.34",
            "BDT",
            "BDT",
            "12.34",
            0);
        var callback = new Dictionary<string, string?>
        {
            ["tran_id"] = started.TransactionId,
            ["val_id"] = "gateway-id"
        };

        var firstResult = await service.HandleCallbackAsync("success", callback, CancellationToken.None);
        var firstExpiry = (await db.TenantLicenses.IgnoreQueryFilters().SingleAsync()).ExpiresAt;
        var duplicateResult = await service.HandleCallbackAsync("success", callback, CancellationToken.None);

        Assert.Equal("Completed", firstResult.Status);
        Assert.Equal("Completed", duplicateResult.Status);
        Assert.Equal(firstExpiry, (await db.TenantLicenses.IgnoreQueryFilters().SingleAsync()).ExpiresAt);
        Assert.Equal("STARTER", (await db.TenantLicenses.IgnoreQueryFilters().SingleAsync()).PlanCode);
        Assert.Equal("Completed", (await db.TenantLicensePayments.IgnoreQueryFilters().SingleAsync()).Status);
        Assert.Equal("https://gateway.example/checkout", started.GatewayUrl);
        Assert.Contains("license", gateway.Initiation!.ProductName, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(httpContext.User.FindFirstValue("tenant_id"));
    }

    [Fact]
    public async Task StartRejectsUnpricedOrNonBdtTermWithoutOpeningCheckout()
    {
        await using var db = CreateContext();
        await SeedAsync(db);
        var plan = await db.LicensePlans.SingleAsync(item => item.Code == "STARTER");
        plan.MonthlyPriceMinorUnits = 1234;
        plan.PriceCurrencyCode = "USD";
        await db.SaveChangesAsync();
        var gateway = new FakeGateway();
        var service = CreateService(db, gateway, new DefaultHttpContext());
        var request = new StartTenantLicensePaymentRequest(
            "STARTER",
            "Monthly",
            "Workspace Owner",
            new SslCommerzCustomerDetails(
                "owner@example.com",
                "01700000000",
                "1 Main Street",
                "Dhaka",
                "1000",
                "Bangladesh"));

        var exception = await Assert.ThrowsAsync<SslCommerzPaymentValidationException>(
            () => service.StartAsync(12, 34, request, CancellationToken.None));

        Assert.Contains("priceCurrencyCode", exception.Errors.Keys);
        Assert.Null(gateway.Initiation);
        Assert.Empty(await db.TenantLicensePayments.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task CallbackWithMismatchedAmountRequiresReviewWithoutChangingTheLicense()
    {
        await using var db = CreateContext();
        await SeedAsync(db);
        var gateway = new FakeGateway();
        var service = CreateService(db, gateway, new DefaultHttpContext());
        var request = new StartTenantLicensePaymentRequest(
            "STARTER",
            "Monthly",
            "Workspace Owner",
            new SslCommerzCustomerDetails(
                "owner@example.com",
                "01700000000",
                "1 Main Street",
                "Dhaka",
                "1000",
                "Bangladesh"));
        var started = await service.StartAsync(12, 34, request, CancellationToken.None);
        gateway.Validation = new SslCommerzValidationResult(
            "VALID",
            started.TransactionId,
            "gateway-id",
            "12.35",
            "BDT",
            "BDT",
            "12.35",
            0);

        var result = await service.HandleCallbackAsync(
            "success",
            new Dictionary<string, string?>
            {
                ["tran_id"] = started.TransactionId,
                ["val_id"] = "gateway-id"
            },
            CancellationToken.None);

        Assert.Equal("RequiresReview", result.Status);
        Assert.Equal("FREE", (await db.TenantLicenses.IgnoreQueryFilters().SingleAsync()).PlanCode);
        Assert.Equal("RequiresReview", (await db.TenantLicensePayments.IgnoreQueryFilters().SingleAsync()).Status);
    }

    [Fact]
    public async Task PaymentStatusRefreshRetriesGatewayValidationAndThenActivatesLicense()
    {
        await using var db = CreateContext();
        await SeedAsync(db);
        var gateway = new FakeGateway { ValidationFailuresRemaining = 1 };
        var service = CreateService(db, gateway, new DefaultHttpContext());
        var request = new StartTenantLicensePaymentRequest(
            "STARTER",
            "Monthly",
            "Workspace Owner",
            new SslCommerzCustomerDetails(
                "owner@example.com",
                "01700000000",
                "1 Main Street",
                "Dhaka",
                "1000",
                "Bangladesh"));
        var started = await service.StartAsync(12, 34, request, CancellationToken.None);
        gateway.Validation = new SslCommerzValidationResult(
            "VALID",
            started.TransactionId,
            "gateway-id",
            "12.34",
            "BDT",
            "BDT",
            "12.34",
            0);
        var callback = new Dictionary<string, string?>
        {
            ["tran_id"] = started.TransactionId,
            ["val_id"] = "gateway-id"
        };

        var firstCallback = await service.HandleCallbackAsync("success", callback, CancellationToken.None);
        var refreshedStatus = await service.GetStatusAsync(12, started.TransactionId, CancellationToken.None);

        Assert.Equal("Initiated", firstCallback.Status);
        Assert.Equal("Completed", refreshedStatus?.Status);
        Assert.Equal("STARTER", (await db.TenantLicenses.IgnoreQueryFilters().SingleAsync()).PlanCode);
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub());
    }

    private static async Task SeedAsync(AppDbContext db)
    {
        await TenantLicenseTestData.SeedCatalogAsync(db);
        var starter = await db.LicensePlans.SingleAsync(item => item.Code == "STARTER");
        starter.MonthlyPriceMinorUnits = 1234;
        starter.PriceCurrencyCode = "BDT";
        db.Tenants.Add(new Tenant { Id = 12, Name = "Workspace", Slug = "workspace" });
        db.TenantLicenses.Add(new TenantLicense
        {
            TenantId = 12,
            PlanCode = "FREE",
            Status = "Active",
            StartsAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Version = 1
        });
        await db.SaveChangesAsync();
    }

    private static TenantLicensePurchaseService CreateService(
        AppDbContext db,
        FakeGateway gateway,
        HttpContext httpContext)
    {
        var currentTenant = new CurrentTenantStub();
        return new TenantLicensePurchaseService(
            db,
            new TenantLicenseService(db, currentTenant, TimeProvider.System),
            gateway,
            new HttpContextAccessor { HttpContext = httpContext },
            Options.Create(new SslCommerzOptions
            {
                StoreId = "test-store",
                StorePassword = "test-password",
                CallbackBaseUrl = "https://api.example.com",
                LicenseReturnUrl = "https://app.example.com"
            }));
    }

    private sealed class FakeGateway : ISslCommerzGatewayClient
    {
        public SslCommerzInitiationRequest? Initiation { get; private set; }
        public int ValidationFailuresRemaining { get; set; }
        public SslCommerzValidationResult Validation { get; set; } = new(
            "VALID", "", "", "", "", "", "", 0);

        public Task<string> InitiateAsync(
            SslCommerzInitiationRequest request,
            CancellationToken cancellationToken)
        {
            Initiation = request;
            return Task.FromResult("https://gateway.example/checkout");
        }

        public Task<SslCommerzValidationResult> ValidateAsync(
            string valueId,
            CancellationToken cancellationToken)
        {
            if (ValidationFailuresRemaining > 0)
            {
                ValidationFailuresRemaining--;
                throw new SslCommerzGatewayException("Temporary gateway failure.");
            }
            return Task.FromResult(Validation);
        }
    }

    private sealed class CurrentTenantStub : ICurrentTenant
    {
        public long? TenantId => 12;
        public long? UserId => 34;
    }
}
