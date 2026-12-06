using Finora.Application.Abstractions;
using Finora.Domain.Entities;
using Finora.Infrastructure.Authentication;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class TenantDataBackupServiceTests
{
    [Fact]
    public async Task RestoreAsCopyCreatesNewTenantAndRemapsTenantOwnedIds()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var currentTenant = new CurrentTenantStub(12, 34);
        await using var db = new AppDbContext(options, currentTenant);
        await TenantLicenseTestData.SeedCatalogAsync(db);
        db.Tenants.Add(new Tenant { Id = 12, Name = "Source workspace", Slug = "source" });
        db.Currencies.Add(new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 });
        db.Users.Add(new ApplicationUser
        {
            Id = 34,
            UserName = "owner@example.test",
            Email = "owner@example.test",
            DisplayName = "Workspace owner",
        });
        db.Companies.Add(new Company
        {
            Id = 56,
            TenantId = 12,
            Code = "ACME",
            LegalName = "Acme Ltd",
            FunctionalCurrencyCode = "USD",
        });
        db.Parties.Add(new Party
        {
            Id = 70,
            TenantId = 12,
            PartyNo = "C-001",
            DisplayName = "Customer One",
            IsCustomer = true,
        });
        db.PartyAddresses.Add(new PartyAddress
        {
            Id = 80,
            TenantId = 12,
            PartyId = 70,
            AddressType = "Billing",
            Line1 = "1 Main Street",
            City = "Example City",
            CountryCode = "US",
            IsDefault = true,
        });
        db.AccountGroups.Add(new AccountGroup
        {
            Id = 90,
            TenantId = 12,
            CompanyId = 56,
            Code = "ASSET",
            Name = "Assets",
            AccountType = "Asset",
            NormalBalance = "Debit",
        });
        db.ChartOfAccounts.Add(new ChartOfAccount
        {
            Id = 100,
            TenantId = 12,
            CompanyId = 56,
            AccountGroupId = 90,
            Code = "1000",
            Name = "Parent account",
        });
        db.ChartOfAccounts.Add(new ChartOfAccount
        {
            Id = 101,
            TenantId = 12,
            CompanyId = 56,
            AccountGroupId = 90,
            ParentId = 100,
            Code = "1100",
            Name = "Child account",
        });
        db.Parties.Add(new Party
        {
            Id = 71,
            TenantId = 99,
            PartyNo = "OTHER-001",
            DisplayName = "Other tenant",
            IsCustomer = true,
        });
        await db.SaveChangesAsync();

        var service = new TenantDataBackupService(db, currentTenant, new TokenServiceStub());
        var backup = await service.ExportAsync(CancellationToken.None);
        Assert.NotNull(backup);

        var restored = await service.RestoreAsCopyAsync(
            new MemoryStream(backup.Content),
            "Restored workspace",
            CancellationToken.None);

        Assert.NotEqual(12, restored.TenantId);
        Assert.Equal("Restored workspace", restored.TenantName);
        Assert.StartsWith("restored-workspace-", restored.WorkspaceSlug);
        Assert.Equal("token-for-34-in-" + restored.TenantId, restored.AccessToken);
        var license = await db.TenantLicenses.IgnoreQueryFilters()
            .SingleAsync(item => item.TenantId == restored.TenantId);
        Assert.Equal("TRIAL", license.PlanCode);
        Assert.Equal("Trial", license.Status);

        var restoredCompany = await db.Companies
            .IgnoreQueryFilters()
            .SingleAsync(company => company.TenantId == restored.TenantId);
        var restoredParty = await db.Parties
            .IgnoreQueryFilters()
            .SingleAsync(party => party.TenantId == restored.TenantId);
        var restoredAddress = await db.PartyAddresses
            .IgnoreQueryFilters()
            .SingleAsync(address => address.TenantId == restored.TenantId);
        var restoredParentAccount = await db.ChartOfAccounts
            .IgnoreQueryFilters()
            .SingleAsync(account =>
                account.TenantId == restored.TenantId &&
                account.Code == "1000");
        var restoredChildAccount = await db.ChartOfAccounts
            .IgnoreQueryFilters()
            .SingleAsync(account =>
                account.TenantId == restored.TenantId &&
                account.Code == "1100");
        Assert.NotEqual(56, restoredCompany.Id);
        Assert.NotEqual(70, restoredParty.Id);
        Assert.Equal("Acme Ltd", restoredCompany.LegalName);
        Assert.Equal("Customer One", restoredParty.DisplayName);
        Assert.Equal(restoredCompany.Id, restored.CompanyId);
        Assert.Equal(restoredParty.Id, restoredAddress.PartyId);
        Assert.Equal(restoredParentAccount.Id, restoredChildAccount.ParentId);
        Assert.True(await db.TenantUsers.IgnoreQueryFilters().AnyAsync(membership =>
            membership.TenantId == restored.TenantId &&
            membership.UserId == 34 &&
            membership.Role == "Owner" &&
            membership.IsActive));
        Assert.False(await db.Parties.IgnoreQueryFilters().AnyAsync(party =>
            party.TenantId == restored.TenantId &&
            party.DisplayName == "Other tenant"));
        Assert.True(await db.Companies.IgnoreQueryFilters().AnyAsync(company =>
            company.TenantId == 12 && company.Id == 56));
    }

    [Fact]
    public async Task RestoreRejectsInvalidArchiveWithoutCreatingWorkspace()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var currentTenant = new CurrentTenantStub(12, 34);
        await using var db = new AppDbContext(options, currentTenant);
        db.Tenants.Add(new Tenant { Id = 12, Name = "Source workspace", Slug = "source" });
        await db.SaveChangesAsync();

        var service = new TenantDataBackupService(db, currentTenant, new TokenServiceStub());
        var exception = await Assert.ThrowsAsync<TenantDataBackupValidationException>(() =>
            service.RestoreAsCopyAsync(
                new MemoryStream([1, 2, 3]),
                "Restored workspace",
                CancellationToken.None));

        Assert.Equal("The selected file is not a valid Finora workspace backup.", exception.Message);
        Assert.Equal(1, await db.Tenants.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task RestoreRejectsBackupsAboveTrialCompanyLimit()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var currentTenant = new CurrentTenantStub(12, 34);
        await using var db = new AppDbContext(options, currentTenant);
        await TenantLicenseTestData.SeedCatalogAsync(db);
        db.Tenants.Add(new Tenant { Id = 12, Name = "Source workspace", Slug = "source" });
        db.Users.Add(new ApplicationUser
        {
            Id = 34,
            UserName = "owner@example.test",
            Email = "owner@example.test",
            DisplayName = "Workspace owner",
        });
        db.Companies.AddRange(
            new Company { TenantId = 12, Code = "ONE", LegalName = "One", FunctionalCurrencyCode = "USD" },
            new Company { TenantId = 12, Code = "TWO", LegalName = "Two", FunctionalCurrencyCode = "USD" },
            new Company { TenantId = 12, Code = "THREE", LegalName = "Three", FunctionalCurrencyCode = "USD" });
        await db.SaveChangesAsync();

        var service = new TenantDataBackupService(db, currentTenant, new TokenServiceStub());
        var backup = await service.ExportAsync(CancellationToken.None);
        Assert.NotNull(backup);

        var exception = await Assert.ThrowsAsync<Finora.Application.Licensing.LicenseLimitExceededException>(() =>
            service.RestoreAsCopyAsync(
                new MemoryStream(backup.Content),
                "Restored workspace",
                CancellationToken.None));

        Assert.Equal("companies", exception.Resource);
        Assert.Equal(3, exception.Current);
        Assert.Equal(2, exception.Limit);
        Assert.Equal(1, await db.Tenants.IgnoreQueryFilters().CountAsync());
        Assert.True(await db.AuditLogs.IgnoreQueryFilters()
            .AnyAsync(item => item.Action == "LicenseLimitDenied"));
    }

    private sealed class CurrentTenantStub(long? tenantId, long? userId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId { get; } = userId;
    }

    private sealed class TokenServiceStub : ITokenService
    {
        public string CreateToken(long userId, string email, long tenantId, string role) =>
            $"token-for-{userId}-in-{tenantId}";
        public string CreateStoreCustomerToken(long userId, string email, long tenantId, long companyId) =>
            $"customer-token-for-{userId}-in-{companyId}";
    }
}
