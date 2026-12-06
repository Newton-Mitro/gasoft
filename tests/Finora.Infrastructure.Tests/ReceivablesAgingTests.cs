using Finora.Application.Abstractions;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class ReceivablesAgingTests
{
    [Fact]
    public async Task GetReceivablesAgingIncludesDatedCreditsAndRefundsOnlyThroughAsOfDate()
    {
        await using var db = CreateContext();
        db.Currencies.Add(new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 });
        db.Companies.Add(new Company
        {
            Id = 56,
            TenantId = 12,
            Code = "TEST",
            LegalName = "Test company",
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
        db.SalesInvoices.Add(new SalesInvoice
        {
            Id = 90,
            TenantId = 12,
            CompanyId = 56,
            CustomerId = 78,
            InvoiceNumber = "INV-1",
            InvoiceDate = new DateOnly(2026, 1, 1),
            DueDate = new DateOnly(2026, 1, 1),
            CurrencyCode = "USD",
            ExchangeRate = 1,
            GrandTotal = 100,
            Status = "Posted"
        });
        db.Payments.AddRange(
            new Payment
            {
                Id = 101,
                TenantId = 12,
                CompanyId = 56,
                PartyId = 78,
                PaymentNumber = "PAY-1",
                Direction = "Receive",
                PaymentDate = new DateOnly(2026, 1, 15),
                CurrencyCode = "USD",
                ExchangeRate = 1,
                Amount = 10,
                AllocatedAmount = 10,
                Status = "Posted"
            },
            new Payment
            {
                Id = 102,
                TenantId = 12,
                CompanyId = 56,
                PartyId = 78,
                PaymentNumber = "PAY-2",
                Direction = "Receive",
                PaymentDate = new DateOnly(2026, 2, 2),
                CurrencyCode = "USD",
                ExchangeRate = 1,
                Amount = 15,
                AllocatedAmount = 15,
                Status = "Posted"
            });
        db.PaymentAllocations.AddRange(
            new PaymentAllocation
            {
                TenantId = 12,
                CompanyId = 56,
                PaymentId = 101,
                SalesInvoiceId = 90,
                Amount = 10
            },
            new PaymentAllocation
            {
                TenantId = 12,
                CompanyId = 56,
                PaymentId = 102,
                SalesInvoiceId = 90,
                Amount = 15
            });
        db.SalesCreditNotes.AddRange(
            new SalesCreditNote
            {
                Id = 201,
                TenantId = 12,
                CompanyId = 56,
                SalesInvoiceId = 90,
                CreditNoteNumber = "CN-1",
                CreditNoteDate = new DateOnly(2026, 1, 20),
                Reason = "Returned item",
                GrandTotal = 20,
                Status = "Posted"
            },
            new SalesCreditNote
            {
                Id = 202,
                TenantId = 12,
                CompanyId = 56,
                SalesInvoiceId = 90,
                CreditNoteNumber = "CN-2",
                CreditNoteDate = new DateOnly(2026, 2, 2),
                Reason = "Future adjustment",
                GrandTotal = 30,
                Status = "Posted"
            });
        db.CustomerRefunds.AddRange(
            new CustomerRefund
            {
                TenantId = 12,
                CompanyId = 56,
                SalesCreditNoteId = 201,
                JournalEntryId = 301,
                RefundNumber = "REF-1",
                RefundDate = new DateOnly(2026, 1, 25),
                Amount = 5,
                FunctionalAmount = 5,
                Status = "Posted"
            },
            new CustomerRefund
            {
                TenantId = 12,
                CompanyId = 56,
                SalesCreditNoteId = 202,
                JournalEntryId = 302,
                RefundNumber = "REF-2",
                RefundDate = new DateOnly(2026, 2, 3),
                Amount = 10,
                FunctionalAmount = 10,
                Status = "Posted"
            });
        await db.SaveChangesAsync();

        var report = await new ReportingService(db)
            .GetReceivablesAgingAsync(56, new DateOnly(2026, 2, 1), CancellationToken.None);

        var document = Assert.Single(Assert.IsType<Finora.Application.Reports.AgingReportDto>(report).Documents);
        Assert.Equal(75m, document.OutstandingAmount);
        Assert.Equal(75m, Assert.Single(report.TotalsByCurrency).Total);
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
