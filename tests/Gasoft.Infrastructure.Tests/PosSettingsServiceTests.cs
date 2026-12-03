using Gasoft.Application.Abstractions;
using Gasoft.Application.Billing;
using Gasoft.Application.Pos;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Gasoft.Infrastructure.Tests;

public sealed class PosSettingsServiceTests
{
    [Fact]
    public async Task SaveValidatesReferencesAndPersistsSettingsForCurrentCompany()
    {
        await using var db = CreateContext();
        SeedSettingsReferences(db);
        await db.SaveChangesAsync();
        var service = new PosSettingsService(db, new CurrentTenantStub(12));

        var invalid = await Assert.ThrowsAsync<PosSettingsValidationException>(() =>
            service.SaveAsync(56, ValidRequest() with { WarehouseId = 999 }, CancellationToken.None));
        Assert.Contains("warehouseId", invalid.Errors.Keys);
        Assert.Empty(await db.PosSettings.ToListAsync());

        var saved = await service.SaveAsync(56, ValidRequest(), CancellationToken.None);

        Assert.NotNull(saved);
        Assert.Equal(1, saved.WarehouseId);
        Assert.Equal(2, saved.JournalId);
        Assert.Equal(3, saved.AccountingPeriodId);
        Assert.Equal(4, saved.RevenueAccountId);
        Assert.Equal(7, saved.LoyaltyLiabilityAccountId);
        Assert.Equal(saved, await service.GetAsync(56, CancellationToken.None));
        Assert.Single(await db.PosSettings.ToListAsync());

        Assert.Null(await service.GetAsync(57, CancellationToken.None));
        Assert.Null(await service.SaveAsync(57, ValidRequest(), CancellationToken.None));
    }

    [Fact]
    public async Task SaveValidatesAndPersistsTaxComponentAccountMappings()
    {
        await using var db = CreateContext();
        SeedSettingsReferences(db);
        db.TaxCodes.Add(new TaxCode
        {
            Id = 2001,
            JurisdictionId = 124,
            CategoryId = 1001,
            Code = "GST-CA",
            TaxType = "GST"
        });
        await db.SaveChangesAsync();
        var service = new PosSettingsService(db, new CurrentTenantStub(12));
        var request = ValidRequest() with
        {
            TaxAccounts = [new TaxAccountMapping(2001, 4)]
        };

        var invalid = await Assert.ThrowsAsync<PosSettingsValidationException>(() =>
            service.SaveAsync(56, request, CancellationToken.None));
        Assert.Contains("taxAccounts[0].accountId", invalid.Errors.Keys);

        var saved = await service.SaveAsync(
            56,
            request with { TaxAccounts = [new TaxAccountMapping(2001, 7)] },
            CancellationToken.None);

        Assert.NotNull(saved);
        Assert.Equal([new TaxAccountMapping(2001, 7)], saved.TaxAccounts);

        var savedWithoutMappingsInRequest = await service.SaveAsync(
            56,
            request with { TaxAccounts = null },
            CancellationToken.None);
        Assert.NotNull(savedWithoutMappingsInRequest);
        Assert.Equal([new TaxAccountMapping(2001, 7)], savedWithoutMappingsInRequest.TaxAccounts);
    }

    [Fact]
    public async Task SaveDefaultsShippingAndCanadianTaxAccountsWhenMappingsAreEmpty()
    {
        await using var db = CreateContext();
        SeedSettingsReferences(db);
        db.TaxJurisdictions.Add(new TaxJurisdiction { Id = 124, Code = "CA", CountryCode = "CA" });
        db.TaxCodes.Add(new TaxCode
        {
            Id = 2001,
            JurisdictionId = 124,
            CategoryId = 1001,
            Code = "GST-CA",
            TaxType = "GST"
        });
        await db.SaveChangesAsync();
        var service = new PosSettingsService(db, new CurrentTenantStub(12));

        var saved = await service.SaveAsync(
            56,
            ValidRequest() with { TaxAccounts = [] },
            CancellationToken.None);

        Assert.NotNull(saved);
        Assert.Equal(8, saved.ShippingRevenueAccountId);
        Assert.Equal([new TaxAccountMapping(2001, 9)], saved.TaxAccounts);
    }

    private static SavePosSettingsRequest ValidRequest() =>
        new(1, 2, 3, 4, 5, 5, null, null, 5, 6, 5, 5, 5, 5, 7, 6);

    private static void SeedSettingsReferences(AppDbContext db)
    {
        db.Companies.AddRange(
            new Company
            {
                Id = 56,
                TenantId = 12,
                Code = "TEST",
                LegalName = "Test company",
                Country = "CA",
                FunctionalCurrencyCode = "USD"
            },
            new Company
            {
                Id = 57,
                TenantId = 99,
                Code = "OTHER",
                LegalName = "Other company",
                FunctionalCurrencyCode = "USD"
            });
        db.Warehouses.Add(new Warehouse { Id = 1, TenantId = 12, CompanyId = 56, Code = "MAIN", Name = "Main" });
        db.Journals.Add(new Journal { Id = 2, TenantId = 12, CompanyId = 56, Code = "GEN", Name = "General", JournalType = "General" });
        db.FiscalYears.Add(new FiscalYear
        {
            Id = 8,
            TenantId = 12,
            CompanyId = 56,
            StartsOn = new DateOnly(2026, 1, 1),
            EndsOn = new DateOnly(2026, 12, 31)
        });
        db.AccountingPeriods.Add(new AccountingPeriod
        {
            Id = 3,
            TenantId = 12,
            CompanyId = 56,
            FiscalYearId = 8,
            StartsOn = new DateOnly(2026, 1, 1),
            EndsOn = new DateOnly(2026, 12, 31)
        });
        db.AccountGroups.AddRange(
            CreateGroup(10, "REV", "Revenue"),
            CreateGroup(11, "AST", "Asset"),
            CreateGroup(12, "EXP", "Expense"),
            CreateGroup(13, "LIA", "Liability"));
        db.ChartOfAccounts.AddRange(
            CreateAccount(4, 10, "4000", "Revenue"),
            CreateAccount(5, 11, "1000", "Cash"),
            CreateAccount(6, 12, "6000", "Expense"),
            CreateAccount(7, 13, "2000", "Loyalty liability"),
            CreateAccount(8, 10, "4300", "Shipping and delivery revenue"),
            CreateAccount(9, 13, "2110", "GST payable"));
    }

    private static AccountGroup CreateGroup(long id, string code, string accountType) =>
        new()
        {
            Id = id,
            TenantId = 12,
            CompanyId = 56,
            Code = code,
            Name = code,
            AccountType = accountType,
            NormalBalance = accountType is "Asset" or "Expense" ? "Debit" : "Credit"
        };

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

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(12));
    }

    private sealed class CurrentTenantStub(long? tenantId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId => 34;
    }
}
