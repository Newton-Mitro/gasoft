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

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(12, 34));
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
