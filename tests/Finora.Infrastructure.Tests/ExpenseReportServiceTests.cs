using System.Reflection;
using Finora.Application.Abstractions;
using Finora.Application.Accounting;
using Finora.Application.Expenses;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class ExpenseReportServiceTests
{
    [Fact]
    public async Task CreatePersistsNormalizedReportAndRestrictsReadToOwner()
    {
        var options = CreateOptions();
        await using var db = CreateContext(options, 12, 34);
        SeedExpenseReferences(db);
        await db.SaveChangesAsync();
        var service = CreateService(db, 12, 34);

        var report = await service.CreateReportAsync(
            56,
            new CreateExpenseReportRequest(
                "  Client visit  ",
                [new ExpenseReportLineRequest(null, new DateOnly(2026, 3, 4), "  Metro ", "  Taxi fare ", 20, 12.50m)]),
            CancellationToken.None);

        Assert.Equal("Client visit", report.Title);
        Assert.Equal("USD", report.CurrencyCode);
        Assert.Equal(12.50m, report.TotalAmount);
        Assert.Equal("Draft", report.Status);
        Assert.True(report.CanEdit);
        Assert.True(report.CanSubmit);
        Assert.Equal("Metro", Assert.Single(report.Lines).Merchant);
        Assert.Equal(12.50m, (await db.ExpenseReports.Include(item => item.Lines).SingleAsync()).Lines.Single().Amount);

        await using var anotherEmployeeDb = CreateContext(options, 12, 35);
        var anotherEmployeeService = CreateService(anotherEmployeeDb, 12, 35);
        Assert.Null(await anotherEmployeeService.GetReportAsync(56, report.Id, false, CancellationToken.None));
        Assert.NotNull(await anotherEmployeeService.GetReportAsync(56, report.Id, true, CancellationToken.None));

        await using var otherTenantDb = CreateContext(options, 99, 34);
        var otherTenantService = CreateService(otherTenantDb, 99, 34);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            otherTenantService.GetReportAsync(56, report.Id, true, CancellationToken.None));
    }

    [Fact]
    public async Task CreateRejectsInvalidAmountPrecisionAndForeignCompanyAccount()
    {
        await using var db = CreateContext(CreateOptions(), 12, 34);
        SeedExpenseReferences(db);
        db.AccountGroups.Add(new AccountGroup
        {
            Id = 12,
            TenantId = 12,
            CompanyId = 57,
            Code = "EXP",
            Name = "Expenses",
            AccountType = "Expense",
            NormalBalance = "Debit"
        });
        db.ChartOfAccounts.Add(new ChartOfAccount
        {
            Id = 21,
            TenantId = 12,
            CompanyId = 57,
            AccountGroupId = 12,
            Code = "6000",
            Name = "Other travel"
        });
        await db.SaveChangesAsync();
        var service = CreateService(db, 12, 34);

        var invalidAmount = await Assert.ThrowsAsync<ExpenseReportValidationException>(() =>
            service.CreateReportAsync(
                56,
                new CreateExpenseReportRequest(
                    "Travel",
                    [new ExpenseReportLineRequest(null, new DateOnly(2026, 3, 4), "Metro", "Taxi", 20, 1.001m)]),
                CancellationToken.None));
        Assert.Contains("lines[0].amount", invalidAmount.Errors.Keys);

        var foreignAccount = await Assert.ThrowsAsync<ExpenseReportValidationException>(() =>
            service.CreateReportAsync(
                56,
                new CreateExpenseReportRequest(
                    "Travel",
                    [new ExpenseReportLineRequest(null, new DateOnly(2026, 3, 4), "Metro", "Taxi", 21, 1m)]),
                CancellationToken.None));
        Assert.Contains("lines[0].accountId", foreignAccount.Errors.Keys);
        Assert.Empty(await db.ExpenseReports.ToListAsync());
    }

    private static void SeedExpenseReferences(AppDbContext db)
    {
        db.Companies.AddRange(
            new Company
            {
                Id = 56,
                TenantId = 12,
                Code = "TEST",
                LegalName = "Test company",
                FunctionalCurrencyCode = "USD"
            },
            new Company
            {
                Id = 57,
                TenantId = 12,
                Code = "OTHER",
                LegalName = "Other company",
                FunctionalCurrencyCode = "USD"
            });
        db.Currencies.Add(new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 });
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

    private static AppDbContext CreateContext(
        DbContextOptions<AppDbContext> options,
        long tenantId,
        long userId) =>
        new(options, new CurrentTenantStub(tenantId, userId));

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static ExpenseReportService CreateService(AppDbContext db, long tenantId, long userId) =>
        new(db, new CurrentTenantStub(tenantId, userId), DispatchProxy.Create<IAccountingService, UnusedAccountingService>());

    private sealed class CurrentTenantStub(long? tenantId, long? userId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId { get; } = userId;
    }

    public class UnusedAccountingService : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new NotSupportedException($"Expense report creation must not call accounting: {targetMethod?.Name}.");
    }
}
