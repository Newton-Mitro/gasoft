using Finora.Application.Abstractions;
using Finora.Application.Accounting;
using Finora.Application.Common;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class AccountingCoreWorkflowTests
{
    [Fact]
    public async Task AccountGroupsAndAccountsCanBeCreatedUpdatedAndValidated()
    {
        await using var db = CreateContext();
        await SeedCompanyAsync(db);
        var service = CreateService(db);

        var group = await service.CreateAccountGroupAsync(
            56, new CreateAccountGroupRequest(" rev ", " Revenue ", "revenue"), CancellationToken.None);
        var parent = await service.CreateAccountAsync(
            56, new CreateAccountRequest(group.Id, "4000", "Revenue", null, false), CancellationToken.None);
        var child = await service.CreateAccountAsync(
            56, new CreateAccountRequest(group.Id, "4010", "Product sales", parent.Id, true), CancellationToken.None);

        Assert.Equal("REV", group.Code);
        Assert.Equal("Credit", group.NormalBalance);
        Assert.Equal(parent.Id, child.ParentId);
        Assert.Equal("4010", child.Code);

        var updated = await service.UpdateAccountAsync(
            56,
            child.Id,
            new UpdateAccountRequest(group.Id, "4020", "Consulting sales", parent.Id, true, false),
            CancellationToken.None);
        var updatedGroup = await service.UpdateAccountGroupAsync(
            56, group.Id, new UpdateAccountGroupRequest("REV", "Income", "Revenue"), CancellationToken.None);

        Assert.Equal("4020", updated!.Code);
        Assert.Equal("Consulting sales", updated.Name);
        Assert.False(updated.IsActive);
        Assert.Equal("Income", updatedGroup!.Name);

        var parentPostingError = await Assert.ThrowsAsync<AccountingValidationException>(() =>
            service.UpdateAccountAsync(
                56,
                parent.Id,
                new UpdateAccountRequest(group.Id, "4000", "Revenue", null, true, true),
                CancellationToken.None));
        Assert.Contains("allowPosting", parentPostingError.Errors.Keys);

        var groupTypeError = await Assert.ThrowsAsync<AccountingValidationException>(() =>
            service.UpdateAccountGroupAsync(
                56, group.Id, new UpdateAccountGroupRequest("REV", "Income", "Expense"), CancellationToken.None));
        Assert.Contains("accountType", groupTypeError.Errors.Keys);
    }

    [Fact]
    public async Task FiscalYearCreatesPeriodsAndPeriodEditsRejectOverlap()
    {
        await using var db = CreateContext();
        await SeedCompanyAsync(db);
        var service = CreateService(db);

        var year = await service.CreateFiscalYearAsync(
            56,
            new CreateFiscalYearRequest(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
            CancellationToken.None);

        var periods = await service.GetPeriodsAsync(56, CancellationToken.None);
        Assert.Equal(12, periods.Count);
        Assert.Equal(new DateOnly(2026, 1, 1), periods.OrderBy(period => period.StartsOn).First().StartsOn);

        var january = periods.Single(period => period.StartsOn == new DateOnly(2026, 1, 1));
        var updated = await service.UpdatePeriodAsync(
            56,
            january.Id,
            new UpdateAccountingPeriodRequest(year.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 30)),
            CancellationToken.None);
        Assert.Equal(new DateOnly(2026, 1, 30), updated!.EndsOn);

        var overlap = await Assert.ThrowsAsync<AccountingValidationException>(() =>
            service.CreatePeriodAsync(
                56,
                new CreateAccountingPeriodRequest(
                    year.Id, new DateOnly(2026, 1, 20), new DateOnly(2026, 2, 5)),
                CancellationToken.None));
        Assert.Contains("startsOn", overlap.Errors.Keys);
    }

    private static AccountingService CreateService(AppDbContext db)
    {
        var tenant = new CurrentTenantStub(12, 34);
        return new AccountingService(db, tenant, new JournalEntryService(db, tenant));
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(12, 34));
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

    private sealed class CurrentTenantStub(long? tenantId, long? userId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId { get; } = userId;
    }
}
