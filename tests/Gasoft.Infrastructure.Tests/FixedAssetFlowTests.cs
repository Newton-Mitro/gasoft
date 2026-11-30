using Gasoft.Application.Abstractions;
using Gasoft.Application.FixedAssets;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Gasoft.Infrastructure.Tests;

public sealed class FixedAssetFlowTests
{
    [Fact]
    public async Task CreateDepreciateAndDisposeFixedAssetSuccessfully()
    {
        await using var db = CreateContext();
        SeedFixedAssetDependencies(db);
        await db.SaveChangesAsync();
        var service = new FixedAssetService(db, new CurrentTenantStub(12, 34));

        var created = await service.CreateAsync(56, new CreateFixedAssetRequest(
            " fa-001 ",
            "  Test Equipment ",
            "  Long-life equipment ",
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 1),
            1200m,
            100m,
            12,
            74,
            73,
            77,
            79,
            80,
            81),
            CancellationToken.None);

        Assert.NotNull(created);
        Assert.Equal("FA-001", created.AssetNumber);
        var asset = await db.FixedAssets.SingleAsync(item => item.Id == created.Id);
        Assert.Equal(1200m, asset.AcquisitionCost);
        Assert.Equal("Active", asset.Status);
        Assert.Single(await db.JournalEntries.Where(entry => entry.Description.StartsWith("Fixed asset acquisition")).ToListAsync());

        var depreciation = await service.DepreciateAsync(56, asset.Id,
            new DepreciateFixedAssetRequest(74, 73), CancellationToken.None);
        Assert.Equal(1, depreciation.PostedPeriods);
        Assert.True(depreciation.PostedAmount > 0);
        Assert.True(depreciation.AccumulatedDepreciation <= 1100m);

        var disposal = await service.DisposeAsync(56, asset.Id,
            new DisposeFixedAssetRequest(
                new DateOnly(2026, 12, 31),
                600m,
                74,
                73,
                82,
                83,
                84),
            CancellationToken.None);

        Assert.Equal("Disposed", disposal.Status);
        Assert.Equal(new DateOnly(2026, 12, 31), disposal.DisposalDate);
        Assert.Equal(600m, disposal.DisposalProceeds);
        var disposed = await db.FixedAssets.SingleAsync(item => item.Id == asset.Id);
        Assert.Equal("Disposed", disposed.Status);
        Assert.NotNull(disposed.DisposalJournalEntryId);
        Assert.Equal(600m, disposed.DisposalProceeds);
        Assert.True(await db.FixedAssetDepreciations.AnyAsync(item => item.FixedAssetId == asset.Id));
        Assert.True(await db.JournalEntries.AnyAsync(entry =>
            entry.Description == "Fixed asset disposal FA-001"));
    }

    [Fact]
    public async Task DisposalRequiresDepreciationAndRejectsClosedPeriod()
    {
        await using var db = CreateContext();
        SeedFixedAssetDependencies(db);
        await db.SaveChangesAsync();
        var asset = await db.FixedAssets.SingleAsync();
        var service = new FixedAssetService(db, new CurrentTenantStub(12, 34));

        await Assert.ThrowsAsync<FixedAssetConflictException>(() =>
            service.DisposeAsync(56, asset.Id,
                new DisposeFixedAssetRequest(
                    new DateOnly(2026, 12, 31), 500m, 74, 73, 82, 83, 84),
                CancellationToken.None));

        var closedPeriod = await db.AccountingPeriods.SingleAsync(item => item.Id == 74);
        closedPeriod.Status = "Closed";
        await db.SaveChangesAsync();
        var exception = await Assert.ThrowsAsync<FixedAssetConflictException>(() =>
            service.DisposeAsync(56, asset.Id,
                new DisposeFixedAssetRequest(
                    new DateOnly(2026, 12, 31), 500m, 74, 73, 82, 83, 84),
                CancellationToken.None));
        Assert.Contains("closed", exception.Message);
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(12, 34));
    }

    private static void SeedFixedAssetDependencies(AppDbContext db)
    {
        db.AddRange(
            new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 },
            new Company
            {
                Id = 56,
                TenantId = 12,
                Code = "TEST",
                LegalName = "Test Company",
                FunctionalCurrencyCode = "USD"
            },
            new AccountingPeriod
            {
                Id = 74,
                TenantId = 12,
                CompanyId = 56,
                FiscalYearId = 75,
                StartsOn = new DateOnly(2026, 1, 1),
                EndsOn = new DateOnly(2026, 12, 31),
                Status = "Open"
            },
            new Journal
            {
                Id = 73,
                TenantId = 12,
                CompanyId = 56,
                Code = "GEN",
                Name = "General",
                JournalType = "General",
                IsActive = true
            },
            new AccountGroup
            {
                Id = 76,
                TenantId = 12,
                CompanyId = 56,
                Code = "ASSET",
                Name = "Assets",
                AccountType = "Asset",
                NormalBalance = "Debit"
            },
            new AccountGroup
            {
                Id = 78,
                TenantId = 12,
                CompanyId = 56,
                Code = "EXPENSE",
                Name = "Expenses",
                AccountType = "Expense",
                NormalBalance = "Debit"
            },
            new AccountGroup
            {
                Id = 85,
                TenantId = 12,
                CompanyId = 56,
                Code = "REVENUE",
                Name = "Revenue",
                AccountType = "Revenue",
                NormalBalance = "Credit"
            },
            new ChartOfAccount
            {
                Id = 77,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 76,
                Code = "1400",
                Name = "Equipment"
            },
            new ChartOfAccount
            {
                Id = 79,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 76,
                Code = "1490",
                Name = "Accumulated depreciation"
            },
            new ChartOfAccount
            {
                Id = 80,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 78,
                Code = "6200",
                Name = "Depreciation expense"
            },
            new ChartOfAccount
            {
                Id = 81,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 76,
                Code = "2000",
                Name = "Credit account"
            },
            new ChartOfAccount
            {
                Id = 82,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 76,
                Code = "1000",
                Name = "Cash"
            },
            new ChartOfAccount
            {
                Id = 83,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 85,
                Code = "4200",
                Name = "Gain"
            },
            new ChartOfAccount
            {
                Id = 84,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 78,
                Code = "7000",
                Name = "Loss"
            },
            new FixedAsset
            {
                Id = 90,
                TenantId = 12,
                CompanyId = 56,
                AssetNumber = "FA-EXISTING",
                Name = "Existing equipment",
                AcquisitionDate = new DateOnly(2026, 1, 1),
                InServiceDate = new DateOnly(2026, 1, 1),
                AcquisitionCost = 1000m,
                ResidualValue = 100m,
                UsefulLifeMonths = 12,
                AssetAccountId = 77,
                AccumulatedDepreciationAccountId = 79,
                DepreciationExpenseAccountId = 80,
                Status = "Active"
            });
    }

    private sealed class CurrentTenantStub(long? tenantId, long? userId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId { get; } = userId;
    }
}
