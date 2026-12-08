using Finora.Application.Abstractions;
using Finora.Application.Licensing;
using Finora.Domain.Entities;
using Finora.Infrastructure.Authentication;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class TenantLicenseServiceTests
{
    [Fact]
    public async Task PlatformTenantPageFiltersSearchesAndReturnsStablePageMetadata()
    {
        await using var db = CreateContext();
        await TenantLicenseTestData.SeedCatalogAsync(db);
        var tenants = new[]
        {
            new Tenant { Id = 12, Name = "Alpha", Slug = "alpha" },
            new Tenant { Id = 13, Name = "Beta", Slug = "beta" },
            new Tenant { Id = 14, Name = "Gamma", Slug = "gamma" }
        };
        db.Tenants.AddRange(tenants);
        db.TenantLicenses.AddRange(tenants.Select(tenant => new TenantLicense
        {
            TenantId = tenant.Id,
            PlanCode = "FREE",
            Status = "Active",
            StartsAt = Utc(2026, 1, 1),
            UpdatedAt = Utc(2026, 1, 1),
            Version = 1
        }));
        await db.SaveChangesAsync();

        var service = CreateService(db, Utc(2026, 1, 1));
        var secondPage = await service.GetPlatformTenantsPageAsync(
            2, 2, null, CancellationToken.None);
        var searchResults = await service.GetPlatformTenantsPageAsync(
            1, 25, "BETA", CancellationToken.None);

        Assert.Equal(3, secondPage.TotalCount);
        Assert.Equal(2, secondPage.TotalPages);
        Assert.Equal(2, secondPage.Page);
        Assert.Equal(["Gamma"], secondPage.Items.Select(item => item.TenantName));
        Assert.Equal(1, searchResults.TotalCount);
        Assert.Equal(["Beta"], searchResults.Items.Select(item => item.TenantName));
    }

    [Fact]
    public async Task PlatformLicensePaymentsSearchesByWorkspaceAndStatusAndPagesNewestFirst()
    {
        await using var db = CreateContext();
        await TenantLicenseTestData.SeedCatalogAsync(db);
        db.Tenants.AddRange(
            new Tenant { Id = 12, Name = "Northwind", Slug = "northwind" },
            new Tenant { Id = 13, Name = "Contoso", Slug = "contoso" });
        db.TenantLicensePayments.AddRange(
            NewLicensePayment(12, "LIC-NORTHWIND-OLD", "Completed", Utc(2026, 1, 3)),
            NewLicensePayment(12, "LIC-NORTHWIND-FAILED", "Failed", Utc(2026, 1, 6)),
            NewLicensePayment(13, "LIC-CONTOSO", "Completed", Utc(2026, 1, 5)));
        await db.SaveChangesAsync();

        var service = CreateService(db, Utc(2026, 1, 7));
        var firstPage = await service.GetPlatformLicensePaymentsPageAsync(
            1, 2, null, null, CancellationToken.None);
        var searchResults = await service.GetPlatformLicensePaymentsPageAsync(
            1, 25, "NORTHWIND", " completed ", CancellationToken.None);
        var secondPage = await service.GetPlatformLicensePaymentsPageAsync(
            2, 2, null, null, CancellationToken.None);

        Assert.Equal(3, firstPage.TotalCount);
        Assert.Equal(2, firstPage.TotalPages);
        Assert.Equal(["LIC-NORTHWIND-FAILED", "LIC-CONTOSO"],
            firstPage.Items.Select(item => item.TransactionId));
        Assert.Equal(1, searchResults.TotalCount);
        Assert.Equal("Northwind", Assert.Single(searchResults.Items).TenantName);
        Assert.Equal("LIC-NORTHWIND-OLD", Assert.Single(secondPage.Items).TransactionId);
    }

    [Fact]
    public async Task ExpiredTrialFallsBackToFreeWithoutRemovingExistingUsage()
    {
        await using var db = CreateContext();
        await TenantLicenseTestData.SeedCatalogAsync(db);
        db.Tenants.Add(new Tenant { Id = 12, Name = "Workspace", Slug = "workspace" });
        db.TenantLicenses.Add(new TenantLicense
        {
            TenantId = 12,
            PlanCode = "TRIAL",
            Status = "Trial",
            StartsAt = Utc(2026, 1, 1),
            ExpiresAt = Utc(2026, 1, 15),
            TrialStartedAt = Utc(2026, 1, 1),
            UpdatedAt = Utc(2026, 1, 1),
            Version = 1
        });
        db.Companies.AddRange(
            NewCompany(12, 1, "ONE"),
            NewCompany(12, 2, "TWO"));
        db.TenantUsers.Add(new TenantUser { TenantId = 12, UserId = 34, Role = "Owner", IsActive = true });
        await db.SaveChangesAsync();

        var service = CreateService(db, Utc(2026, 1, 15));
        var summary = await service.GetSummaryAsync(12, CancellationToken.None);

        Assert.Equal("FREE", summary.PlanCode);
        Assert.Equal("Expired", summary.Status);
        Assert.Equal(2, summary.CompanyUsage);
        Assert.Equal(1, summary.CompanyLimit);
        Assert.True(summary.IsOverQuota);
        Assert.Equal(2, await db.Companies.IgnoreQueryFilters().CountAsync());
        Assert.True(await db.TenantUsers.IgnoreQueryFilters().AnyAsync());
    }

    [Fact]
    public async Task PaidLicenseKeepsItsEntitlementDuringGraceAndFallsBackAtBoundary()
    {
        await using var db = CreateContext();
        await TenantLicenseTestData.SeedCatalogAsync(db);
        db.Tenants.Add(new Tenant { Id = 12, Name = "Workspace", Slug = "workspace" });
        db.TenantLicenses.Add(new TenantLicense
        {
            TenantId = 12,
            PlanCode = "STARTER",
            Status = "Active",
            StartsAt = Utc(2026, 1, 1),
            ExpiresAt = Utc(2026, 2, 1),
            BillingTerm = "Monthly",
            UpdatedAt = Utc(2026, 1, 1),
            Version = 1
        });
        await db.SaveChangesAsync();

        var inGrace = await CreateService(db, Utc(2026, 2, 7))
            .GetSummaryAsync(12, CancellationToken.None);
        Assert.Equal("STARTER", inGrace.PlanCode);
        Assert.Equal("PastDue", inGrace.Status);
        Assert.Equal(Utc(2026, 2, 8), inGrace.GraceEndsAt);
        Assert.Equal(3, inGrace.CompanyLimit);

        var expired = await CreateService(db, Utc(2026, 2, 8))
            .GetSummaryAsync(12, CancellationToken.None);
        Assert.Equal("FREE", expired.PlanCode);
        Assert.Equal("Expired", expired.Status);
        Assert.Equal(1, expired.CompanyLimit);
    }

    [Fact]
    public async Task QuotaDenialIsAuditedAndIncludesCurrentUsageAndLimit()
    {
        await using var db = CreateContext();
        await TenantLicenseTestData.SeedLicenseAsync(db, 12, "FREE", 1, 2);
        db.Companies.Add(NewCompany(12, 1, "ONE"));
        await db.SaveChangesAsync();
        var service = CreateService(db, Utc(2026, 1, 1));

        var exception = await Assert.ThrowsAsync<LicenseLimitExceededException>(
            () => service.EnsureCompanyCapacityAsync(12, CancellationToken.None));

        Assert.Equal("companies", exception.Resource);
        Assert.Equal(1, exception.Current);
        Assert.Equal(1, exception.Limit);
        var audit = await db.AuditLogs.IgnoreQueryFilters()
            .SingleAsync(item => item.Action == "LicenseLimitDenied");
        Assert.Equal("LicenseLimitDenied", audit.Action);
        Assert.Contains("\"resource\":\"companies\"", audit.DetailsJson);
    }

    [Fact]
    public async Task PlanUpdateChangesCatalogValuesAndWritesAuditRecord()
    {
        await using var db = CreateContext();
        await TenantLicenseTestData.SeedCatalogAsync(db);
        var service = CreateService(db, Utc(2026, 1, 1));

        var updated = await service.UpdatePlanAsync(
            "STARTER",
            34,
            new UpdateLicensePlanRequest("Starter Plus", 5, 10, null, false),
            CancellationToken.None);

        Assert.Equal("Starter Plus", updated.Name);
        Assert.Equal(5, updated.MaxCompanies);
        Assert.Equal(10, updated.MaxActiveMembers);
        Assert.False(updated.IsAvailable);
        var audit = await db.AuditLogs.IgnoreQueryFilters()
            .SingleAsync(item => item.Action == "LicensePlanUpdated");
        Assert.Equal("STARTER", audit.EntityId);
        Assert.Contains("\"maxCompanies\":5", audit.DetailsJson);
    }

    [Fact]
    public async Task PlanUpdateCannotDisableTrialOrSetInvalidTrialDuration()
    {
        await using var db = CreateContext();
        await TenantLicenseTestData.SeedCatalogAsync(db);
        var service = CreateService(db, Utc(2026, 1, 1));

        var exception = await Assert.ThrowsAsync<LicenseAssignmentValidationException>(
            () => service.UpdatePlanAsync(
                "TRIAL",
                34,
                new UpdateLicensePlanRequest("Trial", 2, 2, 14, false),
                CancellationToken.None));

        Assert.Contains("isAvailable", exception.Errors.Keys);
    }

    [Fact]
    public async Task MonthlyRenewalExtendsFromFutureExpiryAndClampsMonthEnd()
    {
        await using var db = CreateContext();
        await TenantLicenseTestData.SeedCatalogAsync(db);
        db.Tenants.Add(new Tenant { Id = 12, Name = "Workspace", Slug = "workspace" });
        db.TenantLicenses.Add(new TenantLicense
        {
            TenantId = 12,
            PlanCode = "STARTER",
            Status = "Active",
            StartsAt = Utc(2026, 1, 1),
            ExpiresAt = Utc(2026, 3, 31),
            BillingTerm = "Monthly",
            UpdatedAt = Utc(2026, 1, 1),
            Version = 1
        });
        await db.SaveChangesAsync();
        var service = CreateService(db, Utc(2026, 2, 15));

        var updated = await service.AssignAsync(
            12,
            34,
            new AssignTenantLicenseRequest("STARTER", "Monthly", null, null, null),
            CancellationToken.None);

        Assert.Equal(Utc(2026, 4, 30), updated.License.ExpiresAt);
        var secondRenewal = await service.AssignAsync(
            12,
            34,
            new AssignTenantLicenseRequest("STARTER", "Monthly", null, null, null),
            CancellationToken.None);

        Assert.Equal(Utc(2026, 5, 31), secondRenewal.License.ExpiresAt);
        var license = await db.TenantLicenses.IgnoreQueryFilters().SingleAsync();
        Assert.Equal("Monthly", license.BillingTerm);
        Assert.Equal(31, license.RenewalDay);
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub());
    }

    private static TenantLicenseService CreateService(AppDbContext db, DateTimeOffset now) =>
        new(db, new CurrentTenantStub(), new FixedTimeProvider(now));

    private static Company NewCompany(long tenantId, long id, string code) => new()
    {
        TenantId = tenantId,
        Id = id,
        Code = code,
        LegalName = $"Company {code}",
        FunctionalCurrencyCode = "USD"
    };

    private static TenantLicensePayment NewLicensePayment(
        long tenantId,
        string transactionId,
        string status,
        DateTimeOffset createdAt) => new()
    {
        TenantId = tenantId,
        UserId = 34,
        TransactionId = transactionId,
        PlanCode = "STARTER",
        BillingTerm = "Monthly",
        Amount = 250,
        CurrencyCode = "BDT",
        Status = status,
        GatewayTransactionId = status == "Completed" ? $"GW-{transactionId}" : null,
        CreatedAt = createdAt,
        UpdatedAt = createdAt
    };

    private static DateTimeOffset Utc(int year, int month, int day) =>
        new(year, month, day, 0, 0, 0, TimeSpan.Zero);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class CurrentTenantStub : ICurrentTenant
    {
        public long? TenantId => 12;
        public long? UserId => 34;
    }
}
