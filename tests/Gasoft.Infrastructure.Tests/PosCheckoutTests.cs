using System.Reflection;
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
                    new PosPaymentTenderRequest("Card", 6, 114)
                ]),
            CancellationToken.None);

        Assert.Equal(18m, sale.Invoice.GrandTotal);
        Assert.Equal("Posted", sale.Invoice.Status);
        Assert.Equal(3, sale.Payments.Count);
        Assert.Equal(["Cash", "Card", "Loyalty points"], sale.Payments.Select(payment => payment.PaymentMethod));
        Assert.Equal([10m, 6m, 2m], sale.Payments.Select(payment => payment.Amount));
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
