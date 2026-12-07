using Finora.Application.Abstractions;
using Finora.Application.BankReconciliation;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class BankReconciliationServiceTests
{
    [Fact]
    public async Task CreateBankAccountNormalizesFieldsAndLinksCompanyAssetAccount()
    {
        await using var db = CreateContext();
        await SeedCompanyAndBankLedgerAccountAsync(db);
        var service = CreateService(db, new CurrentTenantStub(12, 34));

        var account = await service.CreateBankAccountAsync(
            56,
            new BankAccountRequest("  Operating  ", "  First Bank ", " ab12 ", " usd ", 92),
            CancellationToken.None);

        Assert.NotNull(account);
        Assert.Equal("Operating", account.Name);
        Assert.Equal("First Bank", account.BankName);
        Assert.Equal("AB12", account.AccountNumberLastFour);
        Assert.Equal("USD", account.CurrencyCode);
        Assert.Equal(92, account.ChartOfAccountId);
        Assert.Equal("1010", account.ChartOfAccountCode);
        Assert.Equal("Operating cash", account.ChartOfAccountName);
        var saved = await db.BankAccounts.SingleAsync();
        Assert.Equal(12, saved.TenantId);
        Assert.True(saved.IsActive);
    }

    [Fact]
    public async Task CreateBankAccountReportsCurrencyAndAccountValidationErrors()
    {
        await using var db = CreateContext();
        await SeedCompanyAndBankLedgerAccountAsync(db);
        var service = CreateService(db, new CurrentTenantStub(12, 34));

        var exception = await Assert.ThrowsAsync<BankReconciliationValidationException>(() =>
            service.CreateBankAccountAsync(
                56,
                new BankAccountRequest("Operating", "First Bank", "123", "EUR", 999),
                CancellationToken.None));

        Assert.Contains("accountNumberLastFour", exception.Errors.Keys);
        Assert.Contains("currencyCode", exception.Errors.Keys);
        Assert.Contains("chartOfAccountId", exception.Errors.Keys);
        Assert.Empty(await db.BankAccounts.ToListAsync());
    }

    [Fact]
    public async Task CreateBankAccountReturnsNullWithoutAnAuthenticatedTenant()
    {
        await using var db = CreateContext();
        await SeedCompanyAndBankLedgerAccountAsync(db);
        var service = CreateService(db, new CurrentTenantStub(null, 34));

        var result = await service.CreateBankAccountAsync(
            56,
            new BankAccountRequest("Operating", "First Bank", "AB12", "USD", 92),
            CancellationToken.None);

        Assert.Null(result);
        Assert.Empty(await db.BankAccounts.ToListAsync());
    }

    [Fact]
    public async Task UpdateBankAccountChangesDetailsAndKeepsItsLedgerAccountLink()
    {
        await using var db = CreateContext();
        await SeedBankAccountAsync(db);
        var service = CreateService(db, new CurrentTenantStub(12, 34));

        var account = await service.UpdateBankAccountAsync(
            56,
            95,
            new BankAccountRequest("  Payroll  ", "  Second Bank ", " xy34 ", " usd ", 92),
            CancellationToken.None);

        Assert.NotNull(account);
        Assert.Equal("Payroll", account.Name);
        Assert.Equal("Second Bank", account.BankName);
        Assert.Equal("XY34", account.AccountNumberLastFour);
        Assert.Equal(92, account.ChartOfAccountId);
        var saved = await db.BankAccounts.SingleAsync(item => item.Id == 95);
        Assert.Equal("Payroll", saved.Name);
        Assert.Equal(92, saved.ChartOfAccountId);
    }

    [Fact]
    public async Task UpdateBankAccountRejectsLedgerAccountAlreadyLinkedElsewhere()
    {
        await using var db = CreateContext();
        await SeedBankAccountAsync(db);
        db.ChartOfAccounts.Add(new ChartOfAccount
        {
            Id = 93,
            TenantId = 12,
            CompanyId = 56,
            AccountGroupId = 91,
            Code = "1020",
            Name = "Savings cash"
        });
        db.BankAccounts.Add(new BankAccount
        {
            Id = 96,
            TenantId = 12,
            CompanyId = 56,
            ChartOfAccountId = 93,
            Name = "Savings",
            BankName = "Third Bank",
            AccountNumberLastFour = "CD34",
            CurrencyCode = "USD"
        });
        await db.SaveChangesAsync();
        var service = CreateService(db, new CurrentTenantStub(12, 34));

        await Assert.ThrowsAsync<BankReconciliationConflictException>(() =>
            service.UpdateBankAccountAsync(
                56,
                95,
                new BankAccountRequest("Operating", "First Bank", "AB12", "USD", 93),
                CancellationToken.None));

        Assert.Equal(92, (await db.BankAccounts.SingleAsync(item => item.Id == 95)).ChartOfAccountId);
    }

    [Fact]
    public async Task UpdateBankAccountReturnsNullWhenAccountIsNotInCompany()
    {
        await using var db = CreateContext();
        await SeedBankAccountAsync(db);
        var service = CreateService(db, new CurrentTenantStub(12, 34));

        var result = await service.UpdateBankAccountAsync(
            56,
            999,
            new BankAccountRequest("Operating", "First Bank", "AB12", "USD", 92),
            CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task ImportStatementParsesQuotedRowsAndSkipsPreviouslyImportedTransactions()
    {
        await using var db = CreateContext();
        await SeedBankAccountAsync(db);
        var service = CreateService(db, new CurrentTenantStub(12, 34));
        const string csv = """
            date,description,amount,reference
            2026-03-01,"Deposit, ATM",125.50,REF-1
            2026-03-02,Service fee,-2.50,REF-2
            """;

        var firstImport = await service.ImportStatementAsync(56, 95, csv, CancellationToken.None);
        var secondImport = await service.ImportStatementAsync(56, 95, csv, CancellationToken.None);

        Assert.Equal(new BankStatementImportResultDto(2, 0, 2), firstImport);
        Assert.Equal(new BankStatementImportResultDto(0, 2, 2), secondImport);
        var transactions = await db.BankStatementTransactions
            .OrderBy(item => item.TransactionDate)
            .ToListAsync();
        Assert.Equal(2, transactions.Count);
        Assert.Equal("Deposit, ATM", transactions[0].Description);
        Assert.Equal(125.50m, transactions[0].Amount);
        Assert.Equal("REF-1", transactions[0].Reference);
        Assert.All(transactions, item => Assert.Equal(12, item.TenantId));
    }

    [Fact]
    public async Task ImportStatementRejectsInvalidRowsWithoutPersistingPartialImports()
    {
        await using var db = CreateContext();
        await SeedBankAccountAsync(db);
        var service = CreateService(db, new CurrentTenantStub(12, 34));

        var exception = await Assert.ThrowsAsync<BankReconciliationValidationException>(() =>
            service.ImportStatementAsync(
                56,
                95,
                "date,description,amount\n2026-03-01,Valid,10\n03/02/2026,Invalid date,20",
                CancellationToken.None));

        Assert.Contains("row3", exception.Errors.Keys);
        Assert.Empty(await db.BankStatementTransactions.ToListAsync());
    }

    private static BankReconciliationService CreateService(AppDbContext db, ICurrentTenant tenant) =>
        new(db, tenant, accounting: null!);

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(12, 34));
    }

    private static async Task SeedCompanyAndBankLedgerAccountAsync(AppDbContext db)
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
        db.AccountGroups.Add(new AccountGroup
        {
            Id = 91,
            TenantId = 12,
            CompanyId = 56,
            Code = "CASH",
            Name = "Cash",
            AccountType = "Asset",
            NormalBalance = "Debit"
        });
        db.ChartOfAccounts.Add(new ChartOfAccount
        {
            Id = 92,
            TenantId = 12,
            CompanyId = 56,
            AccountGroupId = 91,
            Code = "1010",
            Name = "Operating cash"
        });
        await db.SaveChangesAsync();
    }

    private static async Task SeedBankAccountAsync(AppDbContext db)
    {
        await SeedCompanyAndBankLedgerAccountAsync(db);
        db.BankAccounts.Add(new BankAccount
        {
            Id = 95,
            TenantId = 12,
            CompanyId = 56,
            ChartOfAccountId = 92,
            Name = "Operating",
            BankName = "First Bank",
            AccountNumberLastFour = "AB12",
            CurrencyCode = "USD"
        });
        await db.SaveChangesAsync();
    }

    private sealed class CurrentTenantStub(long? tenantId, long? userId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId { get; } = userId;
    }
}
