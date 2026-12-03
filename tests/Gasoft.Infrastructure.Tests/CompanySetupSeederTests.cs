using System.Text.Json;
using Gasoft.Application.Abstractions;
using Gasoft.Application.Billing;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Gasoft.Infrastructure.Tests;

public sealed class CompanySetupSeederTests
{
    [Fact]
    public async Task ExistingCompaniesReceiveMissingLedgerDefaultsIdempotently()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        await using var db = new AppDbContext(options, new CurrentTenantStub());
        db.Companies.AddRange(
            new Company
            {
                TenantId = 12,
                Code = "ACME",
                LegalName = "Acme Ltd",
                FunctionalCurrencyCode = "BDT"
            },
            new Company
            {
                TenantId = 13,
                Code = "NORTH",
                LegalName = "North Ltd",
                FunctionalCurrencyCode = "USD"
            });
        await db.SaveChangesAsync();

        var seededCompanyCount = await CompanySetupSeeder.SeedExistingCompaniesAsync(
            db,
            CancellationToken.None);
        var seededAccounts = await db.ChartOfAccounts.IgnoreQueryFilters().ToListAsync();
        var accountCount = seededAccounts.Count;
        var journalCount = await db.Journals.IgnoreQueryFilters().CountAsync();

        Assert.Equal(2, seededCompanyCount);
        Assert.Contains(
            seededAccounts,
            account => account.CompanyId == 1 && account.Code == "1030" &&
                account.Name == "Card settlement clearing");
        Assert.Contains(
            seededAccounts,
            account => account.CompanyId == 2 && account.Code == "2500" &&
                account.Name == "Loyalty points liability");

        await CompanySetupSeeder.SeedExistingCompaniesAsync(db, CancellationToken.None);

        Assert.Equal(accountCount, await db.ChartOfAccounts.IgnoreQueryFilters().CountAsync());
        Assert.Equal(journalCount, await db.Journals.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task SeederPreservesExistingAccountDefinitions()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        await using var db = new AppDbContext(options, new CurrentTenantStub());
        var company = new Company
        {
            TenantId = 12,
            Code = "ACME",
            LegalName = "Acme Ltd",
            FunctionalCurrencyCode = "BDT"
        };
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        var assetGroup = new AccountGroup
        {
            TenantId = 12,
            CompanyId = company.Id,
            Code = "ASSET",
            Name = "My assets",
            AccountType = "Asset",
            NormalBalance = "Debit"
        };
        db.AccountGroups.Add(assetGroup);
        await db.SaveChangesAsync();
        db.ChartOfAccounts.Add(new ChartOfAccount
        {
            TenantId = 12,
            CompanyId = company.Id,
            AccountGroupId = assetGroup.Id,
            Code = "1000",
            Name = "Custom cash account",
            AllowPosting = false
        });
        await db.SaveChangesAsync();

        await CompanySetupSeeder.SeedLedgerDefaultsAsync(
            db,
            company.TenantId,
            company.Id,
            CancellationToken.None);

        var cashAccount = await db.ChartOfAccounts.IgnoreQueryFilters()
            .SingleAsync(account => account.CompanyId == company.Id && account.Code == "1000");
        Assert.Equal("Custom cash account", cashAccount.Name);
        Assert.False(cashAccount.AllowPosting);
    }

    [Fact]
    public async Task SeederBackfillsEmptyShippingAndCanadianTaxMappings()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        await using var db = new AppDbContext(options, new CurrentTenantStub());
        var company = new Company
        {
            TenantId = 12,
            Code = "NORTH",
            LegalName = "North Ltd",
            Country = "CA",
            FunctionalCurrencyCode = "CAD"
        };
        db.Companies.Add(company);
        db.TaxJurisdictions.Add(new TaxJurisdiction { Id = 124, Code = "CA", CountryCode = "CA" });
        db.TaxCodes.AddRange(
            new TaxCode
            {
                Id = 2001,
                JurisdictionId = 124,
                CategoryId = 1001,
                Code = "GST-CA",
                TaxType = "GST"
            },
            new TaxCode
            {
                Id = 2002,
                JurisdictionId = 124,
                CategoryId = 1001,
                Code = "RST-CA",
                TaxType = "RST"
            });
        await db.SaveChangesAsync();
        var settings = new PosSettings
        {
            TenantId = company.TenantId,
            CompanyId = company.Id,
            TaxAccountsJson = "[]"
        };
        db.PosSettings.Add(settings);
        await db.SaveChangesAsync();

        await CompanySetupSeeder.SeedLedgerDefaultsAsync(
            db,
            company.TenantId,
            company.Id,
            CancellationToken.None);

        var seededAccounts = await db.ChartOfAccounts.IgnoreQueryFilters()
            .Where(account => account.CompanyId == company.Id)
            .ToDictionaryAsync(account => account.Code, account => account.Id);
        var taxMappings = JsonSerializer.Deserialize<TaxAccountMapping[]>(settings.TaxAccountsJson)
            ?? throw new InvalidOperationException("The saved POS tax account mappings are invalid.");
        var mappingsByTaxCode = taxMappings.ToDictionary(mapping => mapping.TaxCodeId, mapping => mapping.AccountId);
        Assert.Equal(seededAccounts["4300"], settings.ShippingRevenueAccountId);
        Assert.Equal(seededAccounts["2110"], mappingsByTaxCode[2001]);
        Assert.Equal(seededAccounts["2150"], mappingsByTaxCode[2002]);
    }

    private sealed class CurrentTenantStub : ICurrentTenant
    {
        public long? TenantId => null;
        public long? UserId => null;
    }
}
