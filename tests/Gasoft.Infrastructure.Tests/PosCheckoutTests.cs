using System.Reflection;
using System.Text.Json;
using Gasoft.Application.Abstractions;
using Gasoft.Application.Billing;
using Gasoft.Application.Inventory;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Gasoft.Infrastructure.Tests;

public sealed class PosCheckoutTests
{
    [Fact]
    public async Task QuoteAppliesDiscountBeforeTaxAndCalculatesLoyaltyValue()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 500);
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, UnusedInventoryService>());

        var quote = await service.GetPosSaleQuoteAsync(
            56,
            new PosSaleQuoteRequest(
                78,
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                [new PosSaleLineRequest(90, "Item", 111, null, 2, 10)],
                "Percentage",
                10,
                200),
            CancellationToken.None);

        Assert.Equal(20m, quote.Subtotal);
        Assert.Equal(2m, quote.DiscountAmount);
        Assert.Equal(18m, quote.NetTotal);
        Assert.Equal(0m, quote.TaxTotal);
        Assert.Equal(18m, quote.GrandTotal);
        Assert.Equal(500, quote.AvailablePoints);
        Assert.Equal(200, quote.PointsRedeemed);
        Assert.Equal(2m, quote.PointsRedemptionAmount);
        Assert.Equal(16m, quote.AmountDue);
        Assert.Equal(16, quote.PointsEarned);
    }

    [Fact]
    public async Task SalesTaxAndLoyaltyCanBeDisabledWithoutRewritingExistingPoints()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 500);
        db.CommerceStoreSettings.Add(new CommerceStoreSettings
        {
            TenantId = 12,
            CompanyId = 56,
            StoreSlug = "feature-test",
            TaxCalculationEnabled = false,
            LoyaltyEnabled = false
        });
        await db.SaveChangesAsync();
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, UnusedInventoryService>());
        var request = new PosSaleQuoteRequest(
            78,
            new DateOnly(2026, 11, 29),
            "USD",
            1,
            [new PosSaleLineRequest(90, "Item", 111, 987654, 1, 10)],
            "None",
            0,
            0);

        var quote = await service.GetPosSaleQuoteAsync(56, request, CancellationToken.None);
        var redeemError = await Assert.ThrowsAsync<BillingValidationException>(() =>
            service.GetPosSaleQuoteAsync(
                56,
                request with { PointsToRedeem = 1 },
                CancellationToken.None));

        Assert.Equal(0m, quote.TaxTotal);
        Assert.Empty(quote.TaxComponents ?? []);
        Assert.Equal(0, quote.AvailablePoints);
        Assert.Equal(0, quote.PointsEarned);
        Assert.Contains("pointsToRedeem", redeemError.Errors.Keys);
        Assert.Equal(500, await db.LoyaltyPointTransactions.SumAsync(transaction => transaction.Points));
    }

    [Fact]
    public async Task QuoteRejectsRedeemingMorePointsThanAvailable()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 50);
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, UnusedInventoryService>());

        var exception = await Assert.ThrowsAsync<BillingValidationException>(() =>
            service.GetPosSaleQuoteAsync(
                56,
                new PosSaleQuoteRequest(
                    78,
                    new DateOnly(2026, 11, 29),
                    "USD",
                    1,
                    [new PosSaleLineRequest(90, "Item", 111, null, 1, 10)],
                    "None",
                    0,
                    100),
                CancellationToken.None));

        Assert.Contains("pointsToRedeem", exception.Errors.Keys);
    }

    [Fact]
    public async Task QuoteExcludesReservedPointsButAllowsTheReservedOrderToRedeemThem()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 500);
        db.CommerceOrders.Add(new CommerceOrder
        {
            Id = 901,
            TenantId = 12,
            CompanyId = 56,
            PartyId = 78,
            StoreSlug = "test",
            OrderNumber = "EC-RESERVED-1",
            Status = "PendingPayment",
            PaymentMethod = "Stripe",
            PaymentStatus = "Initiated",
            CustomerName = "Customer",
            CustomerEmail = "customer@example.test",
            CustomerPhone = "5551234567",
            AddressLine1 = "1 Main Street",
            City = "Toronto",
            CountryCode = "CA",
            CurrencyCode = "USD",
            DeliveryMethod = "Standard delivery",
            Subtotal = 20,
            GrandTotal = 18,
            LinesJson = "[]",
            CheckoutRequestJson = "{\"pointsToRedeem\":200}",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, UnusedInventoryService>());
        var saleLines = new[] { new PosSaleLineRequest(90, "Item", 111, null, 2, 10) };

        var otherSaleQuote = await service.GetPosSaleQuoteAsync(
            56,
            new PosSaleQuoteRequest(
                78, new DateOnly(2026, 11, 29), "USD", 1, saleLines, "None", 0, 0),
            CancellationToken.None);
        var reservedOrderQuote = await service.GetCommerceSaleQuoteAsync(
            56,
            new PosSaleQuoteRequest(
                78,
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                saleLines,
                "None",
                0,
                200,
                LoyaltyReservationOrderId: 901),
            CancellationToken.None);

        Assert.Equal(300, otherSaleQuote.AvailablePoints);
        Assert.Equal(500, reservedOrderQuote.AvailablePoints);
        Assert.Equal(200, reservedOrderQuote.PointsRedeemed);
    }

    [Fact]
    public async Task InstallmentServiceCannotReadAnotherTenantsCompany()
    {
        await using var db = CreateContext(99);
        await SeedQuoteAsync(db, earnedPoints: 0);
        var service = new BillingService(
            db,
            new CurrentTenantStub(99, 34),
            DispatchProxy.Create<IInventoryService, UnusedInventoryService>());

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.GetPageAsync(56, 1, 25, new InstallmentSaleFilter(null, null), CancellationToken.None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.GetEligibleInvoicesPageAsync(56, 1, 25, null, CancellationToken.None));
    }

    [Fact]
    public async Task InstallmentServiceDoesNotReadAnotherCompanyInTheSameTenant()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 0);
        db.Companies.Add(new Company
        {
            Id = 57,
            TenantId = 12,
            Code = "OTHER",
            LegalName = "Other company",
            FunctionalCurrencyCode = "USD"
        });
        db.SalesInvoices.Add(new SalesInvoice
        {
            Id = 900,
            TenantId = 12,
            CompanyId = 57,
            CustomerId = 78,
            InvoiceNumber = "INV-OTHER",
            InvoiceDate = new DateOnly(2026, 1, 1),
            DueDate = new DateOnly(2026, 1, 1),
            CurrencyCode = "USD",
            ExchangeRate = 1,
            GrandTotal = 100,
            Status = "Posted"
        });
        db.InstallmentSales.Add(new InstallmentSale
        {
            Id = 901,
            TenantId = 12,
            CompanyId = 57,
            SalesInvoiceId = 900,
            PlanNumber = "PLAN-OTHER",
            Cadence = "Monthly",
            InstallmentCount = 1,
            FirstDueDate = new DateOnly(2026, 1, 1),
            PrincipalAmount = 100
        });
        await db.SaveChangesAsync();
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, UnusedInventoryService>());

        Assert.Null(await service.GetAsync(56, 901, CancellationToken.None));
        Assert.Equal("PLAN-OTHER", (await service.GetAsync(57, 901, CancellationToken.None))!.PlanNumber);
    }

    [Fact]
    public async Task CheckoutPostsSplitTendersAndLoyaltyAccounting()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 500);
        SeedCheckoutAccountsAndPeriod(db);
        await db.SaveChangesAsync();
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, CheckoutInventoryService>());

        var sale = await service.CheckoutPosSaleAsync(
            56,
            new CheckoutPosSaleRequest(
                78,
                "POS-INV-1",
                "POS-PAY-1",
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                [new PosSaleLineRequest(90, "Item", 111, null, 2, 10)],
                501,
                130,
                131,
                112,
                [],
                113,
                117,
                118,
                "Percentage",
                10,
                200,
                115,
                116,
                [
                    new PosPaymentTenderRequest("Cash", 10, 113),
                    new PosPaymentTenderRequest("Card", 6, 114, "TERM-APPROVAL-42")
                ]),
            CancellationToken.None);

        Assert.Equal(18m, sale.Invoice.GrandTotal);
        Assert.Equal("Posted", sale.Invoice.Status);
        Assert.Equal(3, sale.Payments.Count);
        Assert.Equal(["Cash", "Card", "Loyalty points"], sale.Payments.Select(payment => payment.PaymentMethod));
        Assert.Equal([10m, 6m, 2m], sale.Payments.Select(payment => payment.Amount));
        Assert.Equal("TERM-APPROVAL-42", sale.Payments[1].ExternalReference);
        Assert.Equal(
            "TERM-APPROVAL-42",
            db.Payments.Single(payment => payment.PaymentNumber == "POS-PAY-1-02").ExternalReference);
        Assert.All(sale.Payments, payment => Assert.Equal("Posted", payment.Status));
        Assert.Equal(200, sale.PointsRedeemed);
        Assert.Equal(16, sale.PointsEarned);
        Assert.Equal(316, sale.PointsBalance);
        Assert.Contains(
            db.LoyaltyPointTransactions,
            transaction => transaction.SalesInvoiceId == sale.Invoice.Id &&
                           transaction.Type == "Redeem" &&
                           transaction.Points == 200);
        Assert.Contains(
            db.LoyaltyPointTransactions,
            transaction => transaction.SalesInvoiceId == sale.Invoice.Id &&
                           transaction.Type == "Earn" &&
                           transaction.Points == 16);
        Assert.Contains(
            db.JournalEntries.SelectMany(entry => entry.Lines),
            line => line.AccountId == 115 && line.Credit == 0.16m);
    }

    [Fact]
    public async Task CheckoutRejectsExternalReferencesLongerThan120Characters()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 0);
        SeedCheckoutAccountsAndPeriod(db);
        await db.SaveChangesAsync();
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, CheckoutInventoryService>());

        var exception = await Assert.ThrowsAsync<BillingValidationException>(() =>
            service.CheckoutPosSaleAsync(
                56,
                new CheckoutPosSaleRequest(
                    78,
                    "POS-INV-REFERENCE",
                    "POS-PAY-REFERENCE",
                    new DateOnly(2026, 11, 29),
                    "USD",
                    1,
                    [new PosSaleLineRequest(90, "Item", 111, null, 2, 10)],
                    501,
                    130,
                    131,
                    112,
                    [],
                    113,
                    117,
                    118,
                    "None",
                    0,
                    0,
                    115,
                    116,
                    [new PosPaymentTenderRequest("Card", 20, 114, new string('R', 121))]),
                CancellationToken.None));

        Assert.Contains("tenders[0].externalReference", exception.Errors.Keys);
    }

    [Fact]
    public async Task CheckoutPostsEachTaxComponentToItsMappedLiabilityAccount()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 0);
        SeedCheckoutAccountsAndPeriod(db);
        db.ChartOfAccounts.AddRange(
            CreateAccount(119, 121, "2210", "GST payable"),
            CreateAccount(120, 121, "2220", "PST payable"));
        db.TaxCodes.AddRange(
            new TaxCode
            {
                Id = 2201,
                JurisdictionId = 124,
                CategoryId = 1001,
                Code = "GST-TEST",
                TaxType = "GST"
            },
            new TaxCode
            {
                Id = 2202,
                JurisdictionId = 124,
                CategoryId = 1001,
                Code = "PST-TEST",
                TaxType = "PST"
            });
        db.TaxRates.AddRange(
            new TaxRate
            {
                Id = 3201,
                TaxCodeId = 2201,
                RatePercent = 5,
                ValidFrom = new DateOnly(2026, 1, 1)
            },
            new TaxRate
            {
                Id = 3202,
                TaxCodeId = 2202,
                RatePercent = 7,
                ValidFrom = new DateOnly(2026, 1, 1)
            });
        db.TenantTaxRegistrations.Add(new TenantTaxRegistration
        {
            Id = 4001,
            TenantId = 12,
            CompanyId = 56,
            JurisdictionId = 124,
            RegistrationNumber = "TEST-REG"
        });
        await db.SaveChangesAsync();
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, CheckoutInventoryService>());
        var saleLines = new[] { new PosSaleLineRequest(90, "Taxed item", 111, 2201, 1, 10, [2201, 2202]) };
        var quote = await service.GetPosSaleQuoteAsync(
            56,
            new PosSaleQuoteRequest(
                78,
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                saleLines,
                "None",
                0,
                0),
            CancellationToken.None);
        Assert.Equal(2, quote.TaxComponents?.Count);
        Assert.Equal(11.2m, quote.AmountDue);

        var sale = await service.CheckoutPosSaleAsync(
            56,
            new CheckoutPosSaleRequest(
                78,
                "POS-INV-TAX",
                "POS-PAY-TAX",
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                saleLines,
                501,
                130,
                131,
                112,
                [new TaxAccountMapping(2201, 119), new TaxAccountMapping(2202, 120)],
                113,
                117,
                118,
                Tenders: [new PosPaymentTenderRequest("Cash", 11.2m, 113)],
                ApplyLoyaltyRewards: false),
            CancellationToken.None);

        Assert.Equal(1.2m, sale.Invoice.TaxTotal);
        Assert.Collection(
            sale.Invoice.Lines.Single().TaxComponents!,
            component =>
            {
                Assert.Equal("GST-TEST", component.Code);
                Assert.Equal(0.5m, component.Amount);
            },
            component =>
            {
                Assert.Equal("PST-TEST", component.Code);
                Assert.Equal(0.7m, component.Amount);
            });
        Assert.Contains(
            db.JournalEntries.SelectMany(entry => entry.Lines),
            line => line.AccountId == 119 && line.Credit == 0.5m);
        Assert.Contains(
            db.JournalEntries.SelectMany(entry => entry.Lines),
            line => line.AccountId == 120 && line.Credit == 0.7m);
    }

    [Fact]
    public async Task CheckoutReclassifiesDiscountedShippingToShippingRevenue()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 0);
        SeedCheckoutAccountsAndPeriod(db);
        db.ChartOfAccounts.Add(CreateAccount(123, 110, "4300", "Shipping and delivery revenue"));
        await db.SaveChangesAsync();
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, CheckoutInventoryService>());

        var sale = await service.CheckoutPosSaleAsync(
            56,
            new CheckoutPosSaleRequest(
                78,
                "POS-INV-SHIPPING",
                "POS-PAY-SHIPPING",
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                [new PosSaleLineRequest(90, "Item with shipping", 111, null, 2, 12.5m)],
                501,
                130,
                131,
                112,
                [],
                113,
                117,
                118,
                DiscountType: "Percentage",
                DiscountValue: 10,
                Tenders: [new PosPaymentTenderRequest("Cash", 22.5m, 113)],
                ApplyLoyaltyRewards: false,
                ShippingRevenueAccountId: 123,
                ShippingRevenueAmount: 5),
            CancellationToken.None);

        Assert.Equal(22.5m, sale.Invoice.GrandTotal);
        var reclassification = db.JournalEntries.Single(entry =>
            entry.Description == $"POS shipping revenue · {sale.Invoice.InvoiceNumber}");
        Assert.Equal(4.5m, reclassification.TotalDebit);
        Assert.Equal(4.5m, reclassification.TotalCredit);
        Assert.Contains(reclassification.Lines, line =>
            line.AccountId == 111 && line.Debit == 4.5m && line.Credit == 0);
        Assert.Contains(reclassification.Lines, line =>
            line.AccountId == 123 && line.Credit == 4.5m && line.Debit == 0);
    }

    [Fact]
    public async Task CanadianPosQuoteResolvesCompanyLocationAndItemTaxCategoryOnTheServer()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 0);
        var company = await db.Companies.SingleAsync(item => item.Id == 56);
        company.Country = "Canada";
        company.CityRegion = "Vancouver, BC";
        db.Items.Add(new Item
        {
            Id = 90,
            TenantId = 12,
            CategoryId = 1,
            TaxCategoryId = 1001,
            BaseUnitCode = "EA",
            Sku = "TAXED",
            Name = "Taxed item",
            CostingMethod = "FIFO"
        });
        db.TaxJurisdictions.AddRange(
            new TaxJurisdiction { Id = 124, Code = "CA", CountryCode = "CA" },
            new TaxJurisdiction { Id = 1002, Code = "BC", CountryCode = "CA", RegionCode = "BC" });
        db.TaxCodes.AddRange(
            new TaxCode { Id = 2201, JurisdictionId = 124, CategoryId = 1001, Code = "GST-CA", TaxType = "GST" },
            new TaxCode { Id = 2202, JurisdictionId = 1002, CategoryId = 1001, Code = "PST-BC", TaxType = "PST" });
        db.TaxRates.AddRange(
            new TaxRate { Id = 3201, TaxCodeId = 2201, RatePercent = 5, ValidFrom = new DateOnly(2026, 1, 1) },
            new TaxRate { Id = 3202, TaxCodeId = 2202, RatePercent = 7, ValidFrom = new DateOnly(2026, 1, 1) });
        db.TenantTaxRegistrations.AddRange(
            new TenantTaxRegistration
            {
                Id = 4001,
                TenantId = 12,
                CompanyId = 56,
                JurisdictionId = 124,
                RegistrationNumber = "GST-REG"
            },
            new TenantTaxRegistration
            {
                Id = 4002,
                TenantId = 12,
                CompanyId = 56,
                JurisdictionId = 1002,
                RegistrationNumber = "BC-PST-REG"
            });
        await db.SaveChangesAsync();
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, UnusedInventoryService>());

        var commerceQuote = await service.GetCommerceSaleQuoteAsync(
            56,
            new PosSaleQuoteRequest(
                null,
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                [new PosSaleLineRequest(90, "Taxed item", 111, 2201, 1, 10, [2201])],
                "None",
                0,
                0),
            CancellationToken.None);
        Assert.Equal(0.5m, commerceQuote.TaxTotal);
        Assert.Equal(0, commerceQuote.AvailablePoints);

        var quote = await service.GetPosSaleQuoteAsync(
            56,
            new PosSaleQuoteRequest(
                78,
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                [new PosSaleLineRequest(90, "Taxed item", 111, null, 1, 10)],
                "None",
                0,
                0),
            CancellationToken.None);

        Assert.Equal(1.2m, quote.TaxTotal);
        Assert.Collection(
            quote.TaxComponents!,
            component => Assert.Equal(("GST-CA", 0.5m), (component.Code, component.Amount)),
            component => Assert.Equal(("PST-BC", 0.7m), (component.Code, component.Amount)));

        SeedCheckoutAccountsAndPeriod(db);
        db.ChartOfAccounts.AddRange(
            CreateAccount(119, 121, "2210", "GST payable"),
            CreateAccount(120, 121, "2220", "PST payable"));
        db.PosSettings.Add(new PosSettings
        {
            TenantId = 12,
            CompanyId = 56,
            WarehouseId = 501,
            JournalId = 130,
            AccountingPeriodId = 131,
            RevenueAccountId = 111,
            ReceivableAccountId = 112,
            SettlementAccountId = 113,
            InventoryAccountId = 117,
            CostOfGoodsSoldAccountId = 118,
            TaxAccountsJson = JsonSerializer.Serialize(new[]
            {
                new TaxAccountMapping(2201, 119),
                new TaxAccountMapping(2202, 120)
            })
        });
        await db.SaveChangesAsync();

        var checkoutService = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, CheckoutInventoryService>());
        var sale = await checkoutService.CheckoutPosSaleAsync(
            56,
            new CheckoutPosSaleRequest(
                78,
                "POS-INV-CA",
                "POS-PAY-CA",
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                [new PosSaleLineRequest(90, "Taxed item", 111, null, 1, 10)],
                501,
                130,
                131,
                112,
                [],
                113,
                117,
                118,
                Tenders: [new PosPaymentTenderRequest("Cash", 11.2m, 113)],
                ApplyLoyaltyRewards: false),
            CancellationToken.None);

        Assert.Equal(1.2m, sale.Invoice.TaxTotal);
        Assert.Contains(
            db.JournalEntries.SelectMany(entry => entry.Lines),
            line => line.AccountId == 119 && line.Credit == 0.5m);
        Assert.Contains(
            db.JournalEntries.SelectMany(entry => entry.Lines),
            line => line.AccountId == 120 && line.Credit == 0.7m);

        var commerceSale = await checkoutService.CheckoutCommerceSaleAsync(
            56,
            new CheckoutPosSaleRequest(
                78,
                "WEB-INV-CA",
                "WEB-PAY-CA",
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                [new PosSaleLineRequest(90, "Taxed item", 111, 2201, 1, 10, [2201])],
                501,
                130,
                131,
                112,
                [],
                113,
                117,
                118,
                Tenders: [new PosPaymentTenderRequest("Cash", 10.5m, 113)],
                ApplyLoyaltyRewards: false),
            CancellationToken.None);

        Assert.Equal(0.5m, commerceSale.Invoice.TaxTotal);
    }

    [Fact]
    public async Task CheckoutCreatesInstallmentScheduleAndPostsOnlyTheDownPayment()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 0);
        SeedCheckoutAccountsAndPeriod(db);
        await db.SaveChangesAsync();
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, CheckoutInventoryService>());

        var sale = await service.CheckoutPosSaleAsync(
            56,
            new CheckoutPosSaleRequest(
                78,
                "POS-INS-1",
                "POS-INS-PAY-1",
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                [new PosSaleLineRequest(90, "Item", 111, null, 2, 10)],
                501,
                130,
                131,
                112,
                [],
                113,
                117,
                118,
                LoyaltyLiabilityAccountId: 115,
                LoyaltyExpenseAccountId: 116,
                Tenders: [new PosPaymentTenderRequest("Cash", 4, 113)],
                InstallmentSale: new InstallmentSaleTermsRequest(4, 3, "Monthly")),
            CancellationToken.None);

        Assert.NotNull(sale.InstallmentSaleId);
        Assert.Single(sale.Payments);
        Assert.Equal(4m, sale.Payments[0].Amount);
        Assert.Equal("Posted", sale.Payments[0].Status);
        var plan = await db.InstallmentSales
            .Include(item => item.Installments)
            .SingleAsync(item => item.Id == sale.InstallmentSaleId);
        Assert.Equal(20m, plan.PrincipalAmount);
        Assert.Equal(4m, plan.DownPaymentAmount);
        Assert.Equal([4m, 8m, 8m], plan.Installments.OrderBy(item => item.Sequence).Select(item => item.ScheduledAmount));
        var allocation = await db.PaymentAllocations.SingleAsync(
            item => item.PaymentId == sale.Payments[0].Id);
        Assert.Equal(plan.Id, allocation.InstallmentSaleId);
        Assert.Equal(plan.Installments.OrderBy(item => item.Sequence).First().Id, allocation.InstallmentId);
        Assert.Equal(20m, sale.Invoice.GrandTotal);
    }

    [Fact]
    public async Task CheckoutAllowsInstallmentSaleWithoutAnUpfrontPayment()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 0);
        SeedCheckoutAccountsAndPeriod(db);
        await db.SaveChangesAsync();
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, CheckoutInventoryService>());

        var sale = await service.CheckoutPosSaleAsync(
            56,
            new CheckoutPosSaleRequest(
                78,
                "POS-INS-2",
                "POS-INS-PAY-2",
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                [new PosSaleLineRequest(90, "Item", 111, null, 2, 10)],
                501,
                130,
                131,
                112,
                [],
                113,
                117,
                118,
                LoyaltyLiabilityAccountId: 115,
                LoyaltyExpenseAccountId: 116,
                Tenders: [],
                InstallmentSale: new InstallmentSaleTermsRequest(0, 3, "Monthly")),
            CancellationToken.None);

        Assert.NotNull(sale.InstallmentSaleId);
        Assert.Null(sale.Payment);
        Assert.Empty(sale.Payments);
        Assert.Equal(20m, sale.Invoice.GrandTotal);
        Assert.Equal(0m, sale.Invoice.AllocatedTotal);
    }

    [Fact]
    public async Task InstallmentCollectionPostsPartialReceiptAndIsIdempotent()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 0);
        SeedCheckoutAccountsAndPeriod(db);
        await db.SaveChangesAsync();
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, CheckoutInventoryService>());
        var sale = await service.CheckoutPosSaleAsync(
            56,
            new CheckoutPosSaleRequest(
                78,
                "POS-INS-3",
                "POS-INS-PAY-3",
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                [new PosSaleLineRequest(90, "Item", 111, null, 2, 10)],
                501,
                130,
                131,
                112,
                [],
                113,
                117,
                118,
                LoyaltyLiabilityAccountId: 115,
                LoyaltyExpenseAccountId: 116,
                Tenders: [new PosPaymentTenderRequest("Cash", 4, 113)],
                InstallmentSale: new InstallmentSaleTermsRequest(4, 3, "Monthly")),
            CancellationToken.None);
        var plan = await db.InstallmentSales
            .Include(item => item.Installments)
            .SingleAsync(item => item.Id == sale.InstallmentSaleId);
        var installment = plan.Installments.OrderBy(item => item.Sequence).Skip(1).First();
        var request = new CollectInstallmentSaleRequest(
            plan.Revision,
            "INS-COLLECT-3",
            new DateOnly(2026, 11, 29),
            "Cash",
            130,
            131,
            113,
            112,
            [new InstallmentCollectionAllocation(installment.Id, 3)]);

        var collection = await service.CollectAsync(56, plan.Id, request, CancellationToken.None);
        var retry = await service.CollectAsync(56, plan.Id, request, CancellationToken.None);

        Assert.NotNull(collection);
        Assert.NotNull(retry);
        Assert.Equal(3m, collection.Payment.Amount);
        Assert.Equal("Posted", collection.Payment.Status);
        Assert.Equal(7m, collection.Plan.PaidAmount);
        Assert.Equal(5m, collection.Plan.Installments.Single(row => row.Id == installment.Id).RemainingAmount);
        Assert.Equal(collection.Payment.Id, retry.Payment.Id);
        Assert.Equal(2, await db.Payments.CountAsync());
        Assert.Equal(2, await db.PaymentAllocations.CountAsync());
        Assert.Equal(7m, (await db.SalesInvoices.SingleAsync()).AllocatedTotal);

        await Assert.ThrowsAsync<BillingConflictException>(() =>
            service.CollectAsync(
                56,
                plan.Id,
                request with { PaymentNumber = "INS-STALE" },
                CancellationToken.None));
        await Assert.ThrowsAsync<BillingValidationException>(() =>
            service.CollectAsync(
                56,
                plan.Id,
                request with
                {
                    ExpectedRevision = collection.Plan.Revision,
                    PaymentNumber = "INS-OVER",
                    Allocations = [new InstallmentCollectionAllocation(installment.Id, 6)]
                },
                CancellationToken.None));
        Assert.Equal(2, await db.Payments.CountAsync());
    }

    [Fact]
    public async Task ReschedulingAndCancellationPreservePostedPaymentAndScheduleHistory()
    {
        await using var db = CreateContext();
        await SeedQuoteAsync(db, earnedPoints: 0);
        SeedCheckoutAccountsAndPeriod(db);
        await db.SaveChangesAsync();
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, CheckoutInventoryService>());
        var sale = await service.CheckoutPosSaleAsync(
            56,
            new CheckoutPosSaleRequest(
                78,
                "POS-INS-4",
                "POS-INS-PAY-4",
                new DateOnly(2026, 11, 29),
                "USD",
                1,
                [new PosSaleLineRequest(90, "Item", 111, null, 2, 10)],
                501,
                130,
                131,
                112,
                [],
                113,
                117,
                118,
                LoyaltyLiabilityAccountId: 115,
                LoyaltyExpenseAccountId: 116,
                Tenders: [new PosPaymentTenderRequest("Cash", 4, 113)],
                InstallmentSale: new InstallmentSaleTermsRequest(4, 3, "Monthly")),
            CancellationToken.None);
        var plan = await db.InstallmentSales
            .Include(item => item.Installments)
            .SingleAsync(item => item.Id == sale.InstallmentSaleId);
        var secondInstallment = plan.Installments.OrderBy(item => item.Sequence).Skip(1).First();

        var rescheduled = await service.RescheduleAsync(
            56,
            plan.Id,
            new RescheduleInstallmentsRequest(
                plan.Revision,
                [new InstallmentDueDateChange(secondInstallment.Id, new DateOnly(2026, 12, 30))]),
            CancellationToken.None);
        var cancelled = await service.CancelAsync(
            56,
            plan.Id,
            new CancelInstallmentSaleRequest(rescheduled!.Revision),
            CancellationToken.None);

        Assert.NotNull(cancelled);
        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Equal(3, cancelled.Installments.Count);
        Assert.Equal(new DateOnly(2026, 12, 30), cancelled.Installments.Single(row => row.Id == secondInstallment.Id).DueDate);
        Assert.Equal(4m, cancelled.Installments[0].PaidAmount);
        Assert.Single(await db.Payments.ToListAsync());
        Assert.Equal("Posted", (await db.Payments.SingleAsync()).Status);
    }

    private static AppDbContext CreateContext(long tenantId = 12)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(tenantId, 34));
    }

    private static async Task SeedQuoteAsync(AppDbContext db, long earnedPoints)
    {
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
            DisplayName = "Customer",
            IsCustomer = true
        });
        db.AccountGroups.Add(new AccountGroup
        {
            Id = 110,
            TenantId = 12,
            CompanyId = 56,
            Code = "REV",
            Name = "Revenue",
            AccountType = "Revenue",
            NormalBalance = "Credit"
        });
        db.ChartOfAccounts.Add(new ChartOfAccount
        {
            Id = 111,
            TenantId = 12,
            CompanyId = 56,
            AccountGroupId = 110,
            Code = "4000",
            Name = "Sales"
        });
        db.CompanyItemPrices.Add(new CompanyItemPrice
        {
            TenantId = 12,
            CompanyId = 56,
            ItemId = 90,
            CurrencyCode = "USD",
            UnitSellingPrice = 10
        });
        if (earnedPoints > 0)
        {
            db.LoyaltyPointTransactions.Add(new LoyaltyPointTransaction
            {
                TenantId = 12,
                CompanyId = 56,
                PartyId = 78,
                SalesInvoiceId = 999,
                Type = "Earn",
                Points = earnedPoints,
                CurrencyAmount = earnedPoints / 100m,
                TransactionDate = new DateOnly(2026, 11, 1)
            });
        }
        await db.SaveChangesAsync();
    }

    private static void SeedCheckoutAccountsAndPeriod(AppDbContext db)
    {
        db.AccountGroups.AddRange(
            new AccountGroup
            {
                Id = 120,
                TenantId = 12,
                CompanyId = 56,
                Code = "AST",
                Name = "Assets",
                AccountType = "Asset",
                NormalBalance = "Debit"
            },
            new AccountGroup
            {
                Id = 121,
                TenantId = 12,
                CompanyId = 56,
                Code = "LIA",
                Name = "Liabilities",
                AccountType = "Liability",
                NormalBalance = "Credit"
            },
            new AccountGroup
            {
                Id = 122,
                TenantId = 12,
                CompanyId = 56,
                Code = "EXP",
                Name = "Expenses",
                AccountType = "Expense",
                NormalBalance = "Debit"
            });
        db.ChartOfAccounts.AddRange(
            CreateAccount(112, 120, "1100", "Receivables"),
            CreateAccount(113, 120, "1010", "Cash"),
            CreateAccount(114, 120, "1020", "Card settlement"),
            CreateAccount(115, 121, "2200", "Loyalty liability"),
            CreateAccount(116, 122, "6100", "Rewards expense"),
            CreateAccount(117, 120, "1300", "Inventory"),
            CreateAccount(118, 122, "5100", "Cost of goods sold"));
        db.Journals.Add(new Journal
        {
            Id = 130,
            TenantId = 12,
            CompanyId = 56,
            Code = "GEN",
            Name = "General",
            JournalType = "General"
        });
        db.FiscalYears.Add(new FiscalYear
        {
            Id = 140,
            TenantId = 12,
            CompanyId = 56,
            StartsOn = new DateOnly(2026, 1, 1),
            EndsOn = new DateOnly(2026, 12, 31)
        });
        db.AccountingPeriods.Add(new AccountingPeriod
        {
            Id = 131,
            TenantId = 12,
            CompanyId = 56,
            FiscalYearId = 140,
            StartsOn = new DateOnly(2026, 11, 1),
            EndsOn = new DateOnly(2026, 11, 30)
        });
    }

    private static ChartOfAccount CreateAccount(long id, long groupId, string code, string name) =>
        new()
        {
            Id = id,
            TenantId = 12,
            CompanyId = 56,
            AccountGroupId = groupId,
            Code = code,
            Name = name
        };

    private sealed class CurrentTenantStub(long? tenantId, long? userId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId { get; } = userId;
    }

    public class UnusedInventoryService : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new NotSupportedException("A POS total quote does not use inventory services.");
    }

    public class CheckoutInventoryService : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(IInventoryService.IssueAsync))
                return Task.FromResult<StockMovementDto>(null!);

            throw new NotSupportedException($"Unexpected inventory call: {targetMethod?.Name}.");
        }
    }
}
