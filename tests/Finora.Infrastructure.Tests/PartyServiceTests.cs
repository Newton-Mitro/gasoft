using Finora.Application.Abstractions;
using Finora.Application.Parties;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class PartyServiceTests
{
    [Fact]
    public async Task CreateAutomaticallyGeneratesPartyNumbersForEachPartyRole()
    {
        await using var db = CreateContext(CreateOptions(), 12);
        var service = new PartyService(db, new CurrentTenantStub(12));

        var customer = await service.CreateAsync(
            new CreatePartyRequest(null, "Customer One", true, false, null, null, null),
            CancellationToken.None);
        var supplier = await service.CreateAsync(
            new CreatePartyRequest("", "Supplier One", false, true, null, null, null),
            CancellationToken.None);
        var both = await service.CreateAsync(
            new CreatePartyRequest(null, "Customer and Supplier", true, true, null, null, null),
            CancellationToken.None);

        Assert.Equal("CUS-000001", customer.PartyNo);
        Assert.Equal("SUP-000002", supplier.PartyNo);
        Assert.Equal("PTY-000003", both.PartyNo);
        Assert.All(await db.Parties.ToListAsync(), party => Assert.DoesNotContain("AUTO-", party.PartyNo));
    }

    [Fact]
    public async Task CreatePersistsNormalizedPartyAndScopesReadsToTenant()
    {
        var options = CreateOptions();
        await using var db = CreateContext(options, 12);
        db.Currencies.Add(new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 });
        await db.SaveChangesAsync();
        var service = new PartyService(db, new CurrentTenantStub(12));

        var created = await service.CreateAsync(
            new CreatePartyRequest(" C-1 ", "  Customer One  ", true, false, " customer@example.com ", " 555 ", " usd "),
            CancellationToken.None);

        Assert.Equal("C-1", created.PartyNo);
        Assert.Equal("Customer One", created.DisplayName);
        Assert.Equal("customer@example.com", created.Email);
        Assert.Equal("555", created.Phone);
        Assert.Equal("USD", created.DefaultCurrencyCode);
        Assert.Equal(created.Id, (await db.Parties.SingleAsync()).Id);

        await using var otherTenantDb = CreateContext(options, 99);
        var otherTenantService = new PartyService(otherTenantDb, new CurrentTenantStub(99));
        Assert.Null(await otherTenantService.GetAsync(created.Id, CancellationToken.None));
        Assert.Empty(await otherTenantService.GetAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CreateAddressValidatesCountryCodeAndPersistsNormalizedDefaultAddress()
    {
        await using var db = CreateContext(CreateOptions(), 12);
        db.Parties.Add(new Party
        {
            TenantId = 12,
            PartyNo = "C-1",
            DisplayName = "Customer",
            IsCustomer = true
        });
        await db.SaveChangesAsync();
        var service = new PartyService(db, new CurrentTenantStub(12));

        var invalid = await Assert.ThrowsAsync<PartyValidationException>(() =>
            service.CreateAddressAsync(
                1,
                new CreatePartyAddressRequest("Billing", "1 Main St", null, "Dhaka", null, null, "BGD", true),
                CancellationToken.None));
        Assert.Contains("countryCode", invalid.Errors.Keys);
        Assert.Empty(await db.PartyAddresses.ToListAsync());

        var address = await service.CreateAddressAsync(
            1,
            new CreatePartyAddressRequest(" billing ", " 1 Main St ", null, " Dhaka ", null, null, "bd", true),
            CancellationToken.None);

        Assert.NotNull(address);
        Assert.Equal("BILLING", address.AddressType);
        Assert.Equal("1 Main St", address.Line1);
        Assert.Equal("Dhaka", address.City);
        Assert.Equal("BD", address.CountryCode);
        Assert.True(address.IsDefault);
        Assert.Single(await db.PartyAddresses.ToListAsync());
    }

    [Fact]
    public async Task GetPageFiltersByCustomerAndSupplierRoleBeforePaging()
    {
        await using var db = CreateContext(CreateOptions(), 12);
        db.Parties.AddRange(
            new Party { TenantId = 12, PartyNo = "C-1", DisplayName = "Customer", IsCustomer = true },
            new Party { TenantId = 12, PartyNo = "S-1", DisplayName = "Supplier", IsSupplier = true },
            new Party { TenantId = 12, PartyNo = "B-1", DisplayName = "Both", IsCustomer = true, IsSupplier = true });
        await db.SaveChangesAsync();
        var service = new PartyService(db, new CurrentTenantStub(12));

        var customers = await service.GetPageAsync(1, 25, CancellationToken.None, isCustomer: true);
        var suppliers = await service.GetPageAsync(1, 25, CancellationToken.None, isSupplier: true);

        Assert.Equal(new[] { "Both", "Customer" }, customers.Items.Select(party => party.DisplayName));
        Assert.Equal(new[] { "Both", "Supplier" }, suppliers.Items.Select(party => party.DisplayName));
    }

    [Fact]
    public async Task GetPageSearchesCustomerNumberNameEmailAndPhoneBeforePaging()
    {
        await using var db = CreateContext(CreateOptions(), 12);
        db.Parties.AddRange(
            new Party
            {
                TenantId = 12,
                PartyNo = "CUS-1",
                DisplayName = "Rina Ahmed",
                Email = "rina@example.com",
                IsCustomer = true
            },
            new Party
            {
                TenantId = 12,
                PartyNo = "CUS-2",
                DisplayName = "Sam Lee",
                Phone = "+8801700000000",
                IsCustomer = true
            },
            new Party
            {
                TenantId = 12,
                PartyNo = "SUP-3",
                DisplayName = "Supplier",
                IsSupplier = true
            });
        await db.SaveChangesAsync();
        var service = new PartyService(db, new CurrentTenantStub(12));

        var customerNumber = await service.GetPageAsync(1, 25, CancellationToken.None, isCustomer: true, search: "cus-1");
        var name = await service.GetPageAsync(1, 25, CancellationToken.None, isCustomer: true, search: "ahmed");
        var email = await service.GetPageAsync(1, 25, CancellationToken.None, isCustomer: true, search: "RINA@EXAMPLE");
        var phone = await service.GetPageAsync(1, 25, CancellationToken.None, isCustomer: true, search: "170000");

        Assert.Equal("Rina Ahmed", Assert.Single(customerNumber.Items).DisplayName);
        Assert.Equal("Rina Ahmed", Assert.Single(name.Items).DisplayName);
        Assert.Equal("Rina Ahmed", Assert.Single(email.Items).DisplayName);
        Assert.Equal("Sam Lee", Assert.Single(phone.Items).DisplayName);
    }

    [Fact]
    public async Task GetPageIncludesCompanyScopedAvailableLoyaltyPoints()
    {
        await using var db = CreateContext(CreateOptions(), 12);
        db.Parties.AddRange(
            new Party { Id = 101, TenantId = 12, PartyNo = "C-1", DisplayName = "Customer One", IsCustomer = true },
            new Party { Id = 102, TenantId = 12, PartyNo = "C-2", DisplayName = "Customer Two", IsCustomer = true });
        db.LoyaltyPointTransactions.AddRange(
            new LoyaltyPointTransaction
            {
                TenantId = 12, CompanyId = 56, PartyId = 101, SalesInvoiceId = 1,
                Type = "Earn", Points = 300, CurrencyAmount = 3, TransactionDate = new DateOnly(2026, 12, 1)
            },
            new LoyaltyPointTransaction
            {
                TenantId = 12, CompanyId = 56, PartyId = 101, SalesInvoiceId = 2,
                Type = "Redeem", Points = 120, CurrencyAmount = 1.2m, TransactionDate = new DateOnly(2026, 12, 2)
            },
            new LoyaltyPointTransaction
            {
                TenantId = 12, CompanyId = 77, PartyId = 101, SalesInvoiceId = 3,
                Type = "Earn", Points = 900, CurrencyAmount = 9, TransactionDate = new DateOnly(2026, 12, 3)
            });
        db.CommerceOrders.Add(new CommerceOrder
        {
            TenantId = 12,
            CompanyId = 56,
            PartyId = 101,
            StoreSlug = "test",
            OrderNumber = "EC-RESERVED-1",
            Status = "PendingPayment",
            PaymentMethod = "Stripe",
            PaymentStatus = "Initiated",
            CustomerName = "Customer One",
            CustomerEmail = "customer@example.test",
            CustomerPhone = "5551234567",
            AddressLine1 = "1 Main Street",
            City = "Toronto",
            CountryCode = "CA",
            CurrencyCode = "USD",
            Subtotal = 20,
            GrandTotal = 19,
            DeliveryMethod = "Standard delivery",
            LinesJson = "[]",
            CheckoutRequestJson = "{\"pointsToRedeem\":50}",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        var service = new PartyService(db, new CurrentTenantStub(12));

        var unscopedPage = await service.GetPageAsync(1, 25, CancellationToken.None, isCustomer: true);
        var page = await service.GetPageAsync(
            1, 25, CancellationToken.None, isCustomer: true, companyId: 56);

        Assert.All(unscopedPage.Items, party => Assert.Null(party.LoyaltyPoints));
        Assert.Equal(130, page.Items.Single(party => party.Id == 101).LoyaltyPoints);
        Assert.Equal(0, page.Items.Single(party => party.Id == 102).LoyaltyPoints);
    }

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static AppDbContext CreateContext(DbContextOptions<AppDbContext> options, long tenantId) =>
        new(options, new CurrentTenantStub(tenantId));

    private sealed class CurrentTenantStub(long? tenantId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId => 34;
    }
}
