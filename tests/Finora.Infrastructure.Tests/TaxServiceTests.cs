using Finora.Application.Abstractions;
using Finora.Application.Taxes;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class TaxServiceTests
{
    [Fact]
    public async Task CreateTaxCodeAndRatePersistsAndListsOnlyTenantOrGlobalCodes()
    {
        await using var db = CreateContext();
        db.Companies.Add(new Company
        {
            Id = 56,
            TenantId = 12,
            Code = "TEST",
            LegalName = "Test company",
            FunctionalCurrencyCode = "USD"
        });
        db.TaxJurisdictions.Add(new TaxJurisdiction { Id = 10, Code = "BD", CountryCode = "BD" });
        db.TaxCategories.Add(new TaxCategory { Id = 20, Code = "VAT", Name = "Value added tax" });
        db.TaxCodes.AddRange(
            new TaxCode { Id = 30, JurisdictionId = 10, CategoryId = 20, Code = "GLOBAL", TaxType = "VAT" },
            new TaxCode
            {
                Id = 31,
                TenantId = 99,
                CompanyId = 56,
                JurisdictionId = 10,
                CategoryId = 20,
                Code = "OTHER-TENANT",
                TaxType = "VAT"
            });
        await db.SaveChangesAsync();
        var service = new TaxService(db, new CurrentTenantStub(12));

        var code = await service.CreateTaxCodeAsync(
            56,
            new TaxCodeRequest(10, 20, " vat-standard ", " VAT "),
            CancellationToken.None);
        Assert.NotNull(code);
        Assert.Equal("VAT-STANDARD", code.Code);
        Assert.Equal("VAT", code.TaxType);

        var rate = await service.CreateTaxRateAsync(
            56,
            code.Id,
            new TaxRateRequest(15, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
            CancellationToken.None);
        Assert.NotNull(rate);
        Assert.Equal(15, rate.RatePercent);
        Assert.Equal(1, await db.TaxRates.CountAsync());

        var codes = await service.GetCompanyTaxCodesAsync(56, CancellationToken.None);
        Assert.NotNull(codes);
        Assert.Equal(["GLOBAL", "VAT-STANDARD"], codes.Select(item => item.Code).Order());
        Assert.DoesNotContain(codes, item => item.Code == "OTHER-TENANT");
    }

    [Fact]
    public async Task CreateTaxRateRejectsInvalidPercentageAndOverlappingPeriod()
    {
        await using var db = CreateContext();
        SeedCompanyAndTaxReferences(db);
        db.TaxCodes.Add(new TaxCode
        {
            Id = 30,
            TenantId = 12,
            CompanyId = 56,
            JurisdictionId = 10,
            CategoryId = 20,
            Code = "VAT",
            TaxType = "VAT"
        });
        db.TaxRates.Add(new TaxRate
        {
            Id = 40,
            TaxCodeId = 30,
            RatePercent = 10,
            ValidFrom = new DateOnly(2026, 1, 1),
            ValidTo = new DateOnly(2026, 6, 30)
        });
        await db.SaveChangesAsync();
        var service = new TaxService(db, new CurrentTenantStub(12));

        var invalidRate = await Assert.ThrowsAsync<TaxValidationException>(() =>
            service.CreateTaxRateAsync(
                56,
                30,
                new TaxRateRequest(100.000001m, new DateOnly(2026, 7, 1), null),
                CancellationToken.None));
        Assert.Contains("ratePercent", invalidRate.Errors.Keys);

        await Assert.ThrowsAsync<TaxConflictException>(() =>
            service.CreateTaxRateAsync(
                56,
                30,
                new TaxRateRequest(12, new DateOnly(2026, 6, 30), new DateOnly(2026, 9, 1)),
                CancellationToken.None));
        Assert.Single(await db.TaxRates.ToListAsync());
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(12));
    }

    private static void SeedCompanyAndTaxReferences(AppDbContext db)
    {
        db.Companies.Add(new Company
        {
            Id = 56,
            TenantId = 12,
            Code = "TEST",
            LegalName = "Test company",
            FunctionalCurrencyCode = "USD"
        });
        db.TaxJurisdictions.Add(new TaxJurisdiction { Id = 10, Code = "BD", CountryCode = "BD" });
        db.TaxCategories.Add(new TaxCategory { Id = 20, Code = "VAT", Name = "Value added tax" });
    }

    private sealed class CurrentTenantStub(long? tenantId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId => 34;
    }
}
