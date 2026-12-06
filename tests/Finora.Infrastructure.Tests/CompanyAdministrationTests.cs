using Finora.Application.Abstractions;
using Finora.Application.Companies;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class CompanyAdministrationTests
{
    [Fact]
    public async Task CreateCompanyValidatesAndSeedsLedgerDefaults()
    {
        await using var db = CreateContext();
        db.Currencies.Add(new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 });
        await db.SaveChangesAsync();
        var currentTenant = new CurrentTenantStub(12, 34);
        await TenantLicenseTestData.SeedLicenseAsync(db, 12, "TRIAL", 2, 2);
        var service = new CompanyAdministrationService(
            db, currentTenant, TenantLicenseTestData.CreateService(db, currentTenant));

        await Assert.ThrowsAsync<CompanyValidationException>(() =>
            service.CreateCompanyAsync(new CreateCompanyRequest(
                "X", "", "BAD", null,
                "not-an-email", "ftp://invalid.test", null, null, null, null, null),
                CancellationToken.None));

        var created = await service.CreateCompanyAsync(new CreateCompanyRequest(
            "  branch-a  ",
            "  Branch A  ",
            " usd ",
            "  555-0100 ",
            "branch@example.test",
            "https://example.test",
            "1 Main Street",
            "Dhaka",
            "1200",
            "Bangladesh",
            "VAT-123"),
            CancellationToken.None);

        Assert.NotNull(created);
        Assert.Equal("BRANCH-A", created.Code);
        Assert.Equal("Branch A", created.LegalName);
        Assert.Equal("USD", created.FunctionalCurrencyCode);
        Assert.Equal("branch@example.test", created.Email);
        Assert.True(await db.Companies.AnyAsync(company =>
            company.TenantId == 12 && company.Code == "BRANCH-A"));
        Assert.True(await db.AccountGroups.AnyAsync(group =>
            group.TenantId == 12 && group.CompanyId == created.Id));
        Assert.True(await db.Journals.AnyAsync(journal =>
            journal.TenantId == 12 && journal.CompanyId == created.Id));
    }

    [Fact]
    public async Task CreateCompanyIsBlockedAtQuotaAndRecordsDenial()
    {
        await using var db = CreateContext();
        db.Currencies.Add(new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 });
        db.Companies.Add(new Company
        {
            Id = 55,
            TenantId = 12,
            Code = "EXISTING",
            LegalName = "Existing Company",
            FunctionalCurrencyCode = "USD"
        });
        await db.SaveChangesAsync();
        var currentTenant = new CurrentTenantStub(12, 34);
        await TenantLicenseTestData.SeedLicenseAsync(db, 12, "FREE", 1, 2);
        var service = new CompanyAdministrationService(
            db, currentTenant, TenantLicenseTestData.CreateService(db, currentTenant));

        var exception = await Assert.ThrowsAsync<Finora.Application.Licensing.LicenseLimitExceededException>(
            () => service.CreateCompanyAsync(new CreateCompanyRequest(
                "BRANCH", "Branch", "USD", null, null, null, null, null, null, null, null),
                CancellationToken.None));

        Assert.Equal("companies", exception.Resource);
        Assert.Equal(1, await db.Companies.CountAsync());
        Assert.True(await db.AuditLogs.IgnoreQueryFilters()
            .AnyAsync(item => item.Action == "LicenseLimitDenied"));
    }

    [Fact]
    public async Task UpdateAndLogoChangesPersistAndCurrencyCannotChangeAfterPostings()
    {
        await using var db = CreateContext();
        db.Currencies.AddRange(
            new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 },
            new Currency { Code = "EUR", Name = "Euro", DecimalPlaces = 2 });
        db.Companies.Add(new Company
        {
            Id = 56,
            TenantId = 12,
            Code = "TEST",
            LegalName = "Test Company",
            FunctionalCurrencyCode = "USD"
        });
        await db.SaveChangesAsync();
        var currentTenant = new CurrentTenantStub(12, 34);
        var service = new CompanyAdministrationService(
            db, currentTenant, TenantLicenseTestData.CreateService(db, currentTenant));

        var updated = await service.UpdateCompanyAsync(56, new UpdateCompanyRequest(
            "  Updated Company ", "EUR", "555", "admin@example.test",
            "http://example.test", "42 Road", "Chattogram", "4000", "BD", "TX-99"),
            CancellationToken.None);
        Assert.NotNull(updated);
        Assert.Equal("Updated Company", updated.LegalName);
        Assert.Equal("EUR", updated.FunctionalCurrencyCode);

        var logo = await service.SetCompanyLogoUrlAsync(
            56, "https://example.test/logo.png", CancellationToken.None);
        Assert.Equal("https://example.test/logo.png", logo?.LogoUrl);

        db.JournalEntries.Add(new JournalEntry
        {
            TenantId = 12,
            CompanyId = 56,
            JournalId = 1,
            AccountingPeriodId = 1,
            EntryDate = new DateOnly(2026, 1, 1),
            Description = "Existing entry",
            Status = "Posted",
            TotalDebit = 10,
            TotalCredit = 10
        });
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<CompanyConflictException>(() =>
            service.UpdateCompanyAsync(56, new UpdateCompanyRequest(
                "Updated Again", "USD", null, null, null, null, null, null, null, null),
                CancellationToken.None));
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(12, 34));
    }

    private sealed class CurrentTenantStub(long? tenantId, long? userId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId { get; } = userId;
    }
}
