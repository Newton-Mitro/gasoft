using Gasoft.Application.Abstractions;
using Gasoft.Application.Accounting;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Gasoft.Infrastructure.Tests;

public sealed class AccountingChartTests
{
    [Fact]
    public async Task CreateAccountGroupNormalizesCodeAndUsesAccountTypeNormalBalance()
    {
        await using var db = CreateContext();
        await SeedCompanyAsync(db);
        var service = CreateService(db);

        var group = await service.CreateAccountGroupAsync(
            56,
            new CreateAccountGroupRequest("  bank-assets ", "Bank assets", "asset"),
            CancellationToken.None);

        Assert.Equal("BANK-ASSETS", group.Code);
        Assert.Equal("Asset", group.AccountType);
        Assert.Equal("Debit", group.NormalBalance);
    }

    [Fact]
    public async Task CreateAccountRequiresNonPostingParentInTheSameGroup()
    {
        await using var db = CreateContext();
        await SeedCompanyAsync(db);
        var group = new AccountGroup
        {
            Id = 101,
            TenantId = 12,
            CompanyId = 56,
            Code = "ASSET",
            Name = "Assets",
            AccountType = "Asset",
            NormalBalance = "Debit"
        };
        db.AccountGroups.Add(group);
        db.ChartOfAccounts.Add(new ChartOfAccount
        {
            Id = 102,
            TenantId = 12,
            CompanyId = 56,
            AccountGroupId = group.Id,
            Code = "1000",
            Name = "Cash",
            AllowPosting = true
        });
        await db.SaveChangesAsync();
        var service = CreateService(db);

        var exception = await Assert.ThrowsAsync<AccountingValidationException>(() =>
            service.CreateAccountAsync(
                56,
                new CreateAccountRequest(group.Id, "1010", "Petty cash", 102, true),
                CancellationToken.None));

        Assert.Contains("parentId", exception.Errors.Keys);
        Assert.Single(await db.ChartOfAccounts.ToListAsync());
    }

    [Fact]
    public async Task AccountPageIncludesDescendantsOfTheRequestedRoot()
    {
        await using var db = CreateContext();
        await SeedCompanyAsync(db);
        db.AccountGroups.Add(new AccountGroup
        {
            Id = 101,
            TenantId = 12,
            CompanyId = 56,
            Code = "ASSET",
            Name = "Assets",
            AccountType = "Asset",
            NormalBalance = "Debit"
        });
        db.ChartOfAccounts.AddRange(
            new ChartOfAccount
            {
                Id = 102,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 101,
                Code = "1000",
                Name = "Cash",
                AllowPosting = false
            },
            new ChartOfAccount
            {
                Id = 103,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 101,
                ParentId = 102,
                Code = "1010",
                Name = "Petty cash"
            },
            new ChartOfAccount
            {
                Id = 104,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 101,
                Code = "1100",
                Name = "Receivables"
            });
        await db.SaveChangesAsync();
        var service = CreateService(db);

        var page = await service.GetAccountsPageAsync(
            56,
            1,
            1,
            null,
            null,
            CancellationToken.None);

        Assert.Equal(2, page.TotalCount);
        Assert.Equal(["1000", "1010"], page.Items.Select(item => item.Code));
        Assert.Equal(3, page.TotalAccounts);
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub());
    }

    private static async Task SeedCompanyAsync(AppDbContext db)
    {
        db.Companies.Add(new Company
        {
            Id = 56,
            TenantId = 12,
            Code = "TEST",
            LegalName = "Test company",
            FunctionalCurrencyCode = "USD"
        });
        await db.SaveChangesAsync();
    }

    private static AccountingService CreateService(AppDbContext db)
    {
        var currentTenant = new CurrentTenantStub();
        return new AccountingService(db, currentTenant, new JournalEntryService(db, currentTenant));
    }

    private sealed class CurrentTenantStub : ICurrentTenant
    {
        public long? TenantId => 12;
        public long? UserId => 34;
    }
}
