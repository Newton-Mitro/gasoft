using Finora.Application.Abstractions;
using Finora.Application.Consolidation;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class ConsolidationServiceTests
{
    [Fact]
    public async Task CreateAndUpdateGroupPersistsRequestedCompanyMemberships()
    {
        await using var db = CreateContext();
        await SeedCompaniesAsync(db);
        var service = new ConsolidationService(db, new CurrentTenantStub(12));

        var created = await service.CreateGroupAsync(
            new ConsolidationGroupRequest("  north  ", "  North region  ", " usd ", [56, 57, 56]),
            CancellationToken.None);

        Assert.NotNull(created);
        Assert.Equal("NORTH", created.Code);
        Assert.Equal("North region", created.Name);
        Assert.Equal("USD", created.ReportingCurrencyCode);
        Assert.Equal(
            new long[] { 56, 57 },
            created.Companies.Select(company => company.Id).Order().ToArray());
        var groupId = created.Id;

        var updated = await service.UpdateGroupAsync(
            groupId,
            new ConsolidationGroupRequest("NORTH", "Northern region", "USD", [57, 58]),
            CancellationToken.None);

        Assert.NotNull(updated);
        Assert.Equal("Northern region", updated.Name);
        Assert.Equal(new long[] { 57, 58 }, updated.Companies.Select(company => company.Id).ToArray());
        Assert.Equal(
            new long[] { 57, 58 },
            (await db.ConsolidationGroupCompanies
                .Where(member => member.ConsolidationGroupId == groupId)
                .OrderBy(member => member.CompanyId)
                .Select(member => member.CompanyId)
                .ToArrayAsync()));
    }

    [Fact]
    public async Task CreateGroupRejectsCompanyFromAnotherTenant()
    {
        await using var db = CreateContext();
        await SeedCompaniesAsync(db);
        db.Companies.Add(new Company
        {
            Id = 59,
            TenantId = 13,
            Code = "OTHER",
            LegalName = "Other tenant company",
            FunctionalCurrencyCode = "USD"
        });
        await db.SaveChangesAsync();
        var service = new ConsolidationService(db, new CurrentTenantStub(12));

        var exception = await Assert.ThrowsAsync<ConsolidationValidationException>(() =>
            service.CreateGroupAsync(
                new ConsolidationGroupRequest("NORTH", "North region", "USD", [56, 59]),
                CancellationToken.None));

        Assert.Contains("companyIds", exception.Errors.Keys);
        Assert.Empty(await db.ConsolidationGroups.ToListAsync());
        Assert.Empty(await db.ConsolidationGroupCompanies.ToListAsync());
    }

    [Fact]
    public async Task CreateGroupRequiresAtLeastTwoCompanies()
    {
        await using var db = CreateContext();
        await SeedCompaniesAsync(db);
        var service = new ConsolidationService(db, new CurrentTenantStub(12));

        var exception = await Assert.ThrowsAsync<ConsolidationValidationException>(() =>
            service.CreateGroupAsync(
                new ConsolidationGroupRequest("NORTH", "North region", "USD", [56]),
                CancellationToken.None));

        Assert.Contains("companyIds", exception.Errors.Keys);
        Assert.Empty(await db.ConsolidationGroups.ToListAsync());
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(12));
    }

    private static async Task SeedCompaniesAsync(AppDbContext db)
    {
        db.Currencies.Add(new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 });
        db.Companies.AddRange(
            new Company
            {
                Id = 56,
                TenantId = 12,
                Code = "NORTH",
                LegalName = "North company",
                FunctionalCurrencyCode = "USD"
            },
            new Company
            {
                Id = 57,
                TenantId = 12,
                Code = "EAST",
                LegalName = "East company",
                FunctionalCurrencyCode = "USD"
            },
            new Company
            {
                Id = 58,
                TenantId = 12,
                Code = "WEST",
                LegalName = "West company",
                FunctionalCurrencyCode = "USD"
            });
        await db.SaveChangesAsync();
    }

    private sealed class CurrentTenantStub(long? tenantId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId => 34;
    }
}
