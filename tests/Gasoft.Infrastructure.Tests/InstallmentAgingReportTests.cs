using Gasoft.Application.Abstractions;
using Gasoft.Application.Reports;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Gasoft.Infrastructure.Tests;

public sealed class InstallmentAgingReportTests
{
    [Fact]
    public async Task GetInstallmentAgingIncludesOnlyActiveCompanySchedulesAndPostedCollectionsThroughAsOfDate()
    {
        await using var db = CreateContext();
        db.Currencies.Add(new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 });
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
        db.Parties.Add(new Party
        {
            Id = 78,
            TenantId = 12,
            PartyNo = "C-1",
            DisplayName = "Customer",
            IsCustomer = true
        });
        db.SalesInvoices.AddRange(
            CreateInvoice(90, 56, "INV-1", "USD"),
            CreateInvoice(91, 56, "INV-2", "USD"),
            CreateInvoice(92, 57, "INV-3", "USD"));
        db.InstallmentSales.AddRange(
            CreatePlan(300, 56, 90, "PLAN-1", "Active"),
            CreatePlan(301, 56, 91, "PLAN-2", "Cancelled"),
            CreatePlan(302, 57, 92, "PLAN-3", "Active"));
        db.Installments.AddRange(
            CreateInstallment(501, 56, 300, 90, 1, new DateOnly(2026, 1, 15), 40),
            CreateInstallment(502, 56, 300, 90, 2, new DateOnly(2026, 3, 1), 60),
            CreateInstallment(503, 56, 301, 91, 1, new DateOnly(2026, 1, 15), 50),
            CreateInstallment(504, 57, 302, 92, 1, new DateOnly(2026, 1, 15), 75));
        db.Payments.AddRange(
            CreatePayment(101, 56, "PAY-1", new DateOnly(2026, 1, 30), "Posted", 10),
            CreatePayment(102, 56, "PAY-2", new DateOnly(2026, 2, 2), "Posted", 5),
            CreatePayment(103, 56, "PAY-3", new DateOnly(2026, 1, 25), "Draft", 8),
            CreatePayment(104, 57, "PAY-4", new DateOnly(2026, 1, 20), "Posted", 20));
        db.PaymentAllocations.AddRange(
            CreateAllocation(201, 56, 101, 90, 300, 501, 10),
            CreateAllocation(202, 56, 102, 90, 300, 502, 5),
            CreateAllocation(203, 56, 103, 90, 300, 502, 8),
            CreateAllocation(204, 57, 104, 92, 302, 504, 20));
        await db.SaveChangesAsync();

        var report = await new ReportingService(db)
            .GetInstallmentAgingAsync(56, new DateOnly(2026, 2, 1), CancellationToken.None);

        var result = Assert.IsType<InstallmentAgingReportDto>(report);
        Assert.Equal(2, result.Installments.Count);
        Assert.All(result.Installments, row => Assert.Equal(300, row.InstallmentSaleId));
        var overdue = Assert.Single(result.Installments, row => row.Sequence == 1);
        Assert.Equal(10m, overdue.PaidAmount);
        Assert.Equal(30m, overdue.RemainingAmount);
        Assert.Equal(17, overdue.DaysPastDue);
        var notYetDue = Assert.Single(result.Installments, row => row.Sequence == 2);
        Assert.Equal(0m, notYetDue.PaidAmount);
        Assert.Equal(60m, notYetDue.RemainingAmount);
        var totals = Assert.Single(result.TotalsByCurrency);
        Assert.Equal("USD", totals.CurrencyCode);
        Assert.Equal(60m, totals.Current);
        Assert.Equal(30m, totals.Days1To30);
        Assert.Equal(90m, totals.Total);

        Assert.Equal(100m, (await db.SalesInvoices.SingleAsync(invoice => invoice.Id == 90)).GrandTotal);
        Assert.Equal(4, await db.PaymentAllocations.CountAsync());
    }

    private static SalesInvoice CreateInvoice(long id, long companyId, string number, string currencyCode) => new()
    {
        Id = id,
        TenantId = 12,
        CompanyId = companyId,
        CustomerId = 78,
        InvoiceNumber = number,
        InvoiceDate = new DateOnly(2026, 1, 1),
        DueDate = new DateOnly(2026, 1, 1),
        CurrencyCode = currencyCode,
        ExchangeRate = 1,
        GrandTotal = 100,
        Status = "Posted"
    };

    private static InstallmentSale CreatePlan(long id, long companyId, long invoiceId, string number, string status) => new()
    {
        Id = id,
        TenantId = 12,
        CompanyId = companyId,
        SalesInvoiceId = invoiceId,
        PlanNumber = number,
        Cadence = "Monthly",
        InstallmentCount = 2,
        FirstDueDate = new DateOnly(2026, 1, 1),
        PrincipalAmount = 100,
        Status = status
    };

    private static Installment CreateInstallment(
        long id,
        long companyId,
        long planId,
        long invoiceId,
        int sequence,
        DateOnly dueDate,
        decimal amount) => new()
    {
        Id = id,
        TenantId = 12,
        CompanyId = companyId,
        InstallmentSaleId = planId,
        SalesInvoiceId = invoiceId,
        Sequence = sequence,
        DueDate = dueDate,
        ScheduledAmount = amount
    };

    private static Payment CreatePayment(
        long id,
        long companyId,
        string number,
        DateOnly date,
        string status,
        decimal amount) => new()
    {
        Id = id,
        TenantId = 12,
        CompanyId = companyId,
        PartyId = 78,
        PaymentNumber = number,
        Direction = "Receive",
        PaymentDate = date,
        CurrencyCode = "USD",
        ExchangeRate = 1,
        Amount = amount,
        AllocatedAmount = amount,
        Status = status
    };

    private static PaymentAllocation CreateAllocation(
        long id,
        long companyId,
        long paymentId,
        long invoiceId,
        long planId,
        long installmentId,
        decimal amount) => new()
    {
        Id = id,
        TenantId = 12,
        CompanyId = companyId,
        PaymentId = paymentId,
        SalesInvoiceId = invoiceId,
        InstallmentSaleId = planId,
        InstallmentId = installmentId,
        Amount = amount
    };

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
