using Finora.Application.Abstractions;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class FinancialStatementReportTests
{
    [Fact]
    public async Task StatementsUsePostedEntriesAndBalanceCurrentEarnings()
    {
        await using var db = CreateContext();
        await SeedLedgerAsync(db);
        var service = new ReportingService(db);

        var trialBalance = await service.GetTrialBalanceAsync(
            56,
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 31),
            CancellationToken.None);
        var incomeStatement = await service.GetIncomeStatementAsync(
            56,
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 31),
            CancellationToken.None);
        var balanceSheet = await service.GetBalanceSheetAsync(
            56,
            new DateOnly(2026, 1, 31),
            CancellationToken.None);

        Assert.NotNull(trialBalance);
        Assert.Equal(100m, trialBalance.TotalDebit);
        Assert.Equal(100m, trialBalance.TotalCredit);
        Assert.Equal(70m, Assert.Single(trialBalance.Accounts, item => item.AccountCode == "1000").Debit);
        Assert.Equal(100m, Assert.Single(trialBalance.Accounts, item => item.AccountCode == "4000").Credit);

        Assert.NotNull(incomeStatement);
        Assert.Equal(100m, incomeStatement.TotalRevenue);
        Assert.Equal(30m, incomeStatement.TotalExpenses);
        Assert.Equal(70m, incomeStatement.NetIncome);
        Assert.Equal(30m, Assert.Single(incomeStatement.Accounts, item => item.AccountCode == "5000").Amount);

        Assert.NotNull(balanceSheet);
        Assert.Equal(70m, balanceSheet.TotalAssets);
        Assert.Equal(70m, balanceSheet.CurrentEarnings);
        Assert.Equal(70m, balanceSheet.TotalLiabilitiesAndEquity);
        Assert.Equal(0m, balanceSheet.BalanceDifference);
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub());
    }

    private static async Task SeedLedgerAsync(AppDbContext db)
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
        db.FiscalYears.Add(new FiscalYear
        {
            Id = 90,
            TenantId = 12,
            CompanyId = 56,
            StartsOn = new DateOnly(2026, 1, 1),
            EndsOn = new DateOnly(2026, 12, 31)
        });
        db.AccountingPeriods.Add(new AccountingPeriod
        {
            Id = 91,
            TenantId = 12,
            CompanyId = 56,
            FiscalYearId = 90,
            StartsOn = new DateOnly(2026, 1, 1),
            EndsOn = new DateOnly(2026, 12, 31)
        });
        db.Journals.Add(new Journal
        {
            Id = 92,
            TenantId = 12,
            CompanyId = 56,
            Code = "GEN",
            Name = "General journal",
            JournalType = "General"
        });
        db.AccountGroups.AddRange(
            new AccountGroup
            {
                Id = 101,
                TenantId = 12,
                CompanyId = 56,
                Code = "ASSET",
                Name = "Assets",
                AccountType = "Asset",
                NormalBalance = "Debit"
            },
            new AccountGroup
            {
                Id = 102,
                TenantId = 12,
                CompanyId = 56,
                Code = "REVENUE",
                Name = "Revenue",
                AccountType = "Revenue",
                NormalBalance = "Credit"
            },
            new AccountGroup
            {
                Id = 103,
                TenantId = 12,
                CompanyId = 56,
                Code = "EXPENSE",
                Name = "Expenses",
                AccountType = "Expense",
                NormalBalance = "Debit"
            });
        db.ChartOfAccounts.AddRange(
            new ChartOfAccount
            {
                Id = 111,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 101,
                Code = "1000",
                Name = "Cash"
            },
            new ChartOfAccount
            {
                Id = 112,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 102,
                Code = "4000",
                Name = "Revenue"
            },
            new ChartOfAccount
            {
                Id = 113,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 103,
                Code = "5000",
                Name = "Operating expense"
            });
        db.JournalEntries.AddRange(
            new JournalEntry
            {
                Id = 200,
                TenantId = 12,
                CompanyId = 56,
                JournalId = 92,
                AccountingPeriodId = 91,
                EntryDate = new DateOnly(2026, 1, 15),
                Description = "Posted entry",
                Status = "Posted"
            },
            new JournalEntry
            {
                Id = 201,
                TenantId = 12,
                CompanyId = 56,
                JournalId = 92,
                AccountingPeriodId = 91,
                EntryDate = new DateOnly(2026, 1, 16),
                Description = "Draft entry",
                Status = "Draft"
            });
        db.JournalLines.AddRange(
            CreateLine(301, 200, 111, debit: 100),
            CreateLine(302, 200, 112, credit: 100),
            CreateLine(303, 200, 113, debit: 30),
            CreateLine(304, 200, 111, credit: 30),
            CreateLine(305, 201, 112, credit: 500));
        await db.SaveChangesAsync();
    }

    private static JournalLine CreateLine(long id, long entryId, long accountId, decimal debit = 0, decimal credit = 0) =>
        new()
        {
            Id = id,
            TenantId = 12,
            CompanyId = 56,
            JournalEntryId = entryId,
            AccountId = accountId,
            TransactionCurrencyCode = "USD",
            Debit = debit,
            Credit = credit,
            FunctionalDebit = debit,
            FunctionalCredit = credit,
            ExchangeRate = 1
        };

    private sealed class CurrentTenantStub : ICurrentTenant
    {
        public long? TenantId => 12;
        public long? UserId => 34;
    }
}
