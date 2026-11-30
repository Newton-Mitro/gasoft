using Gasoft.Application.Abstractions;
using Gasoft.Application.Budgets;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Gasoft.Infrastructure.Tests;

public sealed class BudgetServiceTests
{
    [Fact]
    public async Task CreateAndSaveLinesPersistsValidPlanAndRejectsDuplicateAccountPeriod()
    {
        await using var db = CreateContext();
        SeedBudgetReferences(db);
        await db.SaveChangesAsync();
        var service = new BudgetService(db, new CurrentTenantStub(12));

        var budget = await service.CreateAsync(56, new CreateBudgetRequest("  FY26 Plan  ", 8), CancellationToken.None);

        Assert.NotNull(budget);
        Assert.Equal("FY26 Plan", budget.Name);
        await service.SaveLinesAsync(56, budget.Id, [new BudgetLineRequest(20, 9, 500)], CancellationToken.None);
        var persisted = await db.BudgetLines.SingleAsync();
        Assert.Equal(budget.Id, persisted.BudgetId);
        Assert.Equal(500, persisted.Amount);

        var exception = await Assert.ThrowsAsync<BudgetValidationException>(() =>
            service.SaveLinesAsync(
                56,
                budget.Id,
                [new BudgetLineRequest(20, 9, 200), new BudgetLineRequest(20, 9, 300)],
                CancellationToken.None));
        Assert.Contains("lines", exception.Errors.Keys);
        Assert.Equal(500, (await db.BudgetLines.SingleAsync()).Amount);

        var workspace = await service.GetWorkspaceAsync(56, null, CancellationToken.None);
        Assert.NotNull(workspace);
        Assert.Equal(budget.Id, Assert.Single(workspace.Budgets).Id);
        Assert.Equal(20, Assert.Single(workspace.Accounts).AccountId);
    }

    [Fact]
    public async Task CreateRejectsFiscalYearFromAnotherCompanyAndDoesNotExposeOtherTenantCompany()
    {
        await using var db = CreateContext();
        SeedBudgetReferences(db);
        db.Companies.Add(new Company
        {
            Id = 57,
            TenantId = 99,
            Code = "OTHER",
            LegalName = "Other company",
            FunctionalCurrencyCode = "USD"
        });
        db.FiscalYears.Add(new FiscalYear
        {
            Id = 10,
            TenantId = 99,
            CompanyId = 57,
            StartsOn = new DateOnly(2026, 1, 1),
            EndsOn = new DateOnly(2026, 12, 31)
        });
        await db.SaveChangesAsync();
        var service = new BudgetService(db, new CurrentTenantStub(12));

        var invalid = await Assert.ThrowsAsync<BudgetValidationException>(() =>
            service.CreateAsync(56, new CreateBudgetRequest("Wrong year", 10), CancellationToken.None));
        Assert.Contains("fiscalYearId", invalid.Errors.Keys);
        Assert.Null(await service.CreateAsync(57, new CreateBudgetRequest("Other tenant", 10), CancellationToken.None));
        Assert.Empty(await db.Budgets.ToListAsync());
    }

    private static void SeedBudgetReferences(AppDbContext db)
    {
        db.Companies.Add(new Company
        {
            Id = 56,
            TenantId = 12,
            Code = "TEST",
            LegalName = "Test company",
            FunctionalCurrencyCode = "USD"
        });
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
            Id = 9,
            TenantId = 12,
            CompanyId = 56,
            FiscalYearId = 8,
            StartsOn = new DateOnly(2026, 1, 1),
            EndsOn = new DateOnly(2026, 12, 31)
        });
        db.AccountGroups.Add(new AccountGroup
        {
            Id = 11,
            TenantId = 12,
            CompanyId = 56,
            Code = "EXP",
            Name = "Expenses",
            AccountType = "Expense",
            NormalBalance = "Debit"
        });
        db.ChartOfAccounts.Add(new ChartOfAccount
        {
            Id = 20,
            TenantId = 12,
            CompanyId = 56,
            AccountGroupId = 11,
            Code = "6000",
            Name = "Travel"
        });
    }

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
