using System.Text.Json;
using Gasoft.Application.Abstractions;
using Gasoft.Application.Billing;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Gasoft.Infrastructure.Tests;

public sealed class AdditionalReportTests
{
    [Fact]
    public async Task InventoryReportsUseMovementCostsAndExcludeMovementsAfterTheSelectedDate()
    {
        await using var db = CreateContext();
        db.Currencies.Add(new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 });
        db.Companies.Add(new Company
        {
            Id = 56,
            TenantId = 12,
            Code = "TEST",
            LegalName = "Test company",
            FunctionalCurrencyCode = "USD"
        });
        db.ItemCategories.Add(new ItemCategory { Id = 1, TenantId = 12, Code = "GENERAL", Name = "General" });
        db.Items.Add(new Item
        {
            Id = 2,
            TenantId = 12,
            CategoryId = 1,
            BaseUnitCode = "EA",
            Sku = "SKU-1",
            Name = "Sample item",
            CostingMethod = "FIFO"
        });
        db.Warehouses.Add(new Warehouse
        {
            Id = 3,
            TenantId = 12,
            CompanyId = 56,
            Code = "MAIN",
            Name = "Main warehouse"
        });
        db.StockMovements.AddRange(
            CreateMovement(4, "IN-1", new DateOnly(2026, 1, 10), quantityIn: 10, totalCost: 100),
            CreateMovement(5, "OUT-1", new DateOnly(2026, 1, 20), quantityOut: 3, totalCost: 36),
            CreateMovement(6, "IN-2", new DateOnly(2026, 2, 1), quantityIn: 5, totalCost: 60));
        await db.SaveChangesAsync();

        var service = new ReportingService(db);
        var valuation = await service.GetInventoryValuationAsync(
            56, new DateOnly(2026, 1, 31), CancellationToken.None);
        var movements = await service.GetInventoryMovementsAsync(
            56, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), CancellationToken.None);

        Assert.NotNull(valuation);
        var item = Assert.Single(valuation!.Items);
        Assert.Equal(7m, item.QuantityOnHand);
        Assert.Equal(64m, item.InventoryValue);
        Assert.Equal(9.142857m, item.AverageUnitCost);
        Assert.Equal(64m, valuation.TotalInventoryValue);

        Assert.NotNull(movements);
        Assert.Equal(2, movements.Movements.Count);
        Assert.Equal(100m, movements.TotalCostIn);
        Assert.Equal(36m, movements.TotalCostOut);
    }

    [Fact]
    public async Task CustomerStatementKeepsRunningBalancesAndIncludesOnlyPostedTransactionsThroughPeriodEnd()
    {
        await using var db = CreateContext();
        db.Currencies.Add(new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 });
        db.Companies.Add(new Company
        {
            Id = 56,
            TenantId = 12,
            Code = "TEST",
            LegalName = "Test company",
            FunctionalCurrencyCode = "USD"
        });
        db.Parties.Add(new Party
        {
            Id = 78,
            TenantId = 12,
            PartyNo = "C-1",
            DisplayName = "Customer One",
            IsCustomer = true
        });
        db.SalesInvoices.AddRange(
            CreateInvoice(90, "INV-90", new DateOnly(2026, 1, 15), 100),
            CreateInvoice(91, "INV-91", new DateOnly(2026, 2, 5), 50),
            CreateInvoice(92, "INV-92", new DateOnly(2026, 3, 1), 75));
        db.Payments.AddRange(
            CreatePayment(100, "PAY-100", new DateOnly(2026, 2, 10), "Posted"),
            CreatePayment(101, "PAY-101", new DateOnly(2026, 2, 11), "Draft"));
        db.PaymentAllocations.AddRange(
            CreateAllocation(110, 100, 91, 20),
            CreateAllocation(111, 101, 91, 10));
        await db.SaveChangesAsync();

        var report = await new ReportingService(db).GetCustomerStatementAsync(
            56,
            78,
            new DateOnly(2026, 2, 1),
            new DateOnly(2026, 2, 28),
            CancellationToken.None);

        Assert.NotNull(report);
        var currency = Assert.Single(report!.Currencies);
        Assert.Equal(100m, currency.OpeningBalance);
        Assert.Equal(2, currency.Transactions.Count);
        Assert.Equal(50m, currency.Transactions[0].Amount);
        Assert.Equal(150m, currency.Transactions[0].Balance);
        Assert.Equal(-20m, currency.Transactions[1].Amount);
        Assert.Equal(130m, currency.Transactions[1].Balance);
        Assert.Equal(130m, currency.ClosingBalance);
    }

    [Fact]
    public async Task TaxSummaryReportsEachSavedTaxComponentSeparately()
    {
        await using var db = CreateContext();
        db.Currencies.Add(new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 });
        db.Companies.Add(new Company
        {
            Id = 56,
            TenantId = 12,
            Code = "TEST",
            LegalName = "Test company",
            FunctionalCurrencyCode = "USD"
        });
        db.TaxCategories.Add(new TaxCategory { Id = 1001, Code = "STANDARD", Name = "Standard" });
        db.TaxCodes.AddRange(
            new TaxCode { Id = 2201, JurisdictionId = 124, CategoryId = 1001, Code = "GST-TEST", TaxType = "GST" },
            new TaxCode { Id = 2202, JurisdictionId = 1002, CategoryId = 1001, Code = "PST-TEST", TaxType = "PST" });
        db.SalesInvoices.Add(new SalesInvoice
        {
            Id = 90,
            TenantId = 12,
            CompanyId = 56,
            CustomerId = 78,
            InvoiceNumber = "INV-TAX",
            InvoiceDate = new DateOnly(2026, 11, 29),
            DueDate = new DateOnly(2026, 11, 29),
            CurrencyCode = "USD",
            ExchangeRate = 1,
            GrandTotal = 11.2m,
            Status = "Posted"
        });
        db.SalesInvoiceLines.Add(new SalesInvoiceLine
        {
            Id = 91,
            TenantId = 12,
            CompanyId = 56,
            SalesInvoiceId = 90,
            AccountId = 111,
            TaxCodeId = 2201,
            Description = "Taxed item",
            Quantity = 1,
            UnitPrice = 10,
            NetAmount = 10,
            TaxRatePercent = 12,
            TaxAmount = 1.2m,
            GrossAmount = 11.2m,
            TaxComponentsJson = JsonSerializer.Serialize(new[]
            {
                new TaxComponentDto(2201, "GST-TEST", "GST", 5, 0.5m),
                new TaxComponentDto(2202, "PST-TEST", "PST", 7, 0.7m)
            })
        });
        await db.SaveChangesAsync();

        var report = await new ReportingService(db).GetTaxSummaryAsync(
            56,
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 30),
            CancellationToken.None);

        Assert.NotNull(report);
        Assert.Collection(
            report!.Rows,
            row =>
            {
                Assert.Equal("GST-TEST", row.TaxCode);
                Assert.Equal(10m, row.TaxableAmount);
                Assert.Equal(0.5m, row.TaxAmount);
            },
            row =>
            {
                Assert.Equal("PST-TEST", row.TaxCode);
                Assert.Equal(10m, row.TaxableAmount);
                Assert.Equal(0.7m, row.TaxAmount);
            });
    }

    private static StockMovement CreateMovement(
        long id,
        string number,
        DateOnly date,
        decimal quantityIn = 0,
        decimal quantityOut = 0,
        decimal totalCost = 0) => new()
    {
        Id = id,
        TenantId = 12,
        CompanyId = 56,
        ItemId = 2,
        WarehouseId = 3,
        MovementNumber = number,
        MovementType = quantityIn > 0 ? "Receipt" : "Issue",
        MovementDate = date,
        QuantityIn = quantityIn,
        QuantityOut = quantityOut,
        UnitCost = quantityIn > 0 ? totalCost / quantityIn : totalCost / quantityOut,
        TotalCost = totalCost
    };

    private static SalesInvoice CreateInvoice(long id, string number, DateOnly date, decimal total) => new()
    {
        Id = id,
        TenantId = 12,
        CompanyId = 56,
        CustomerId = 78,
        InvoiceNumber = number,
        InvoiceDate = date,
        DueDate = date,
        CurrencyCode = "USD",
        ExchangeRate = 1,
        GrandTotal = total,
        Status = "Posted"
    };

    private static Payment CreatePayment(long id, string number, DateOnly date, string status) => new()
    {
        Id = id,
        TenantId = 12,
        CompanyId = 56,
        PartyId = 78,
        PaymentNumber = number,
        Direction = "Receive",
        PaymentDate = date,
        CurrencyCode = "USD",
        ExchangeRate = 1,
        Amount = 20,
        AllocatedAmount = 20,
        Status = status
    };

    private static PaymentAllocation CreateAllocation(long id, long paymentId, long invoiceId, decimal amount) => new()
    {
        Id = id,
        TenantId = 12,
        CompanyId = 56,
        PaymentId = paymentId,
        SalesInvoiceId = invoiceId,
        Amount = amount
    };

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub());
    }

    private sealed class CurrentTenantStub : ICurrentTenant
    {
        public long? TenantId => 12;
        public long? UserId => 34;
    }
}
