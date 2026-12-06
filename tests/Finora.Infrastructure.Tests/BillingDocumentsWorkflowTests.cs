using Finora.Application.Abstractions;
using Finora.Application.Billing;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class BillingDocumentsWorkflowTests
{
    [Fact]
    public async Task BillCanBeCreatedAndPostedWithBalancedJournalEntry()
    {
        await using var db = CreateContext();
        await SeedBillDependenciesAsync(db);
        var service = CreateService(db);

        var bill = await service.CreateBillAsync(
            56,
            new CreateBillRequest(
                80,
                " bill-1 ",
                new DateOnly(2026, 6, 15),
                new DateOnly(2026, 7, 15),
                "usd",
                1,
                [new CreateDocumentLineRequest(83, null, "Office supplies", 2, 15m)]),
            CancellationToken.None);

        Assert.Equal("BILL-1", bill.BillNumber);
        Assert.Equal(30m, bill.NetTotal);
        Assert.Equal(30m, bill.GrandTotal);
        Assert.Equal("Draft", bill.Status);

        var posted = await service.PostBillAsync(
            56,
            bill.Id,
            new PostPurchaseBillRequest(81, 82, 84, []),
            CancellationToken.None);

        Assert.Equal("Posted", posted!.Status);
        Assert.Equal(30m, posted.GrandTotal);
        var entry = await db.JournalEntries.Include(item => item.Lines).SingleAsync();
        Assert.Equal(30m, entry.TotalDebit);
        Assert.Equal(30m, entry.TotalCredit);
        Assert.Equal(30m, entry.Lines.Sum(line => line.FunctionalDebit));
        Assert.Equal(30m, entry.Lines.Sum(line => line.FunctionalCredit));

        await Assert.ThrowsAsync<BillingConflictException>(() =>
            service.PostBillAsync(
                56, bill.Id, new PostPurchaseBillRequest(81, 82, 84, []), CancellationToken.None));
    }

    [Fact]
    public async Task BillGeneratesNumberWhenNoneIsProvided()
    {
        await using var db = CreateContext();
        await SeedBillDependenciesAsync(db);
        var service = CreateService(db);

        var bill = await service.CreateBillAsync(
            56,
            new CreateBillRequest(
                80,
                " ",
                new DateOnly(2026, 6, 15),
                new DateOnly(2026, 7, 15),
                "USD",
                1,
                [new CreateDocumentLineRequest(83, null, "Office supplies", 2, 15m)]),
            CancellationToken.None);

        Assert.Matches("^BILL-[A-F0-9]{32}$", bill.BillNumber);
    }

    [Fact]
    public async Task CreditNoteCannotCreditMoreThanItsPostedInvoiceLine()
    {
        await using var db = CreateContext();
        await SeedCreditNoteInvoiceAsync(db);
        var service = CreateService(db);

        var note = await service.CreateSalesCreditNoteAsync(
            56,
            new CreateSalesCreditNoteRequest(
                90,
                " cn-1 ",
                new DateOnly(2026, 2, 1),
                "Returned goods",
                [new CreateCreditNoteLineRequest(91, 2)]),
            CancellationToken.None);

        Assert.Equal("CN-1", note.CreditNoteNumber);
        Assert.Equal(20m, note.NetTotal);
        Assert.Equal(2m, note.TaxTotal);
        Assert.Equal(22m, note.GrandTotal);
        Assert.Equal("Draft", note.Status);

        var posted = await service.PostSalesCreditNoteAsync(
            56,
            note.Id,
            new PostSalesCreditNoteRequest(81, 82, 93, [new TaxAccountMapping(96, 94)]),
            CancellationToken.None);
        Assert.Equal("Posted", posted!.Status);
        Assert.Equal(22m, posted.GrandTotal);
        var invoice = await db.SalesInvoices.SingleAsync(item => item.Id == 90);
        Assert.Equal(22m, invoice.CreditedTotal);
        var entry = await db.JournalEntries.Include(item => item.Lines).SingleAsync();
        Assert.Equal(22m, entry.TotalDebit);
        Assert.Equal(22m, entry.TotalCredit);

        var overCredit = await Assert.ThrowsAsync<BillingValidationException>(() =>
            service.CreateSalesCreditNoteAsync(
                56,
                new CreateSalesCreditNoteRequest(
                    90,
                    "CN-2",
                    new DateOnly(2026, 2, 1),
                    "Returned goods",
                    [new CreateCreditNoteLineRequest(91, 6)]),
                CancellationToken.None));
        Assert.Contains("lines[0]", overCredit.Errors.Keys);
        Assert.Single(await db.SalesCreditNotes.ToListAsync());
    }

    [Fact]
    public async Task CreditAndRefundReconcileUnpaidInstallmentsWithoutChangingPostedCollections()
    {
        await using var db = CreateContext();
        await SeedCreditNoteInvoiceAsync(db);
        var service = CreateService(db);
        var plan = await service.CreateAsync(
            56,
            new CreateInstallmentSaleRequest(90, 0, 0, 3, "Monthly"),
            CancellationToken.None);
        var paidInstallment = plan.Installments[0];
        var invoice = await db.SalesInvoices.SingleAsync(item => item.Id == 90);
        invoice.AllocatedTotal = paidInstallment.ScheduledAmount;
        db.Payments.Add(new Payment
        {
            Id = 101,
            TenantId = 12,
            CompanyId = 56,
            PartyId = 80,
            PaymentNumber = "PAY-1",
            Direction = "Receive",
            PaymentDate = new DateOnly(2026, 1, 15),
            CurrencyCode = "USD",
            ExchangeRate = 1,
            Amount = paidInstallment.ScheduledAmount,
            AllocatedAmount = paidInstallment.ScheduledAmount,
            Status = "Posted"
        });
        db.PaymentAllocations.Add(new PaymentAllocation
        {
            Id = 102,
            TenantId = 12,
            CompanyId = 56,
            PaymentId = 101,
            SalesInvoiceId = 90,
            InstallmentSaleId = plan.Id,
            InstallmentId = paidInstallment.Id,
            Amount = paidInstallment.ScheduledAmount
        });
        await db.SaveChangesAsync();

        var creditNote = await service.CreateSalesCreditNoteAsync(
            56,
            new CreateSalesCreditNoteRequest(
                90,
                "CN-ADJUST",
                new DateOnly(2026, 2, 1),
                "Returned goods",
                [new CreateCreditNoteLineRequest(91, 1)]),
            CancellationToken.None);
        await service.PostSalesCreditNoteAsync(
            56,
            creditNote.Id,
            new PostSalesCreditNoteRequest(81, 82, 93, [new TaxAccountMapping(96, 94)]),
            CancellationToken.None);

        var afterCredit = await service.GetAsync(56, plan.Id, CancellationToken.None);
        Assert.Equal(paidInstallment.ScheduledAmount, afterCredit!.PaidAmount);
        Assert.Equal(44m, afterCredit.Installments.Sum(item => item.ScheduledAmount));
        Assert.Equal(paidInstallment.ScheduledAmount, afterCredit.Installments[0].PaidAmount);

        await service.RefundSalesCreditNoteAsync(
            56,
            creditNote.Id,
            new CreateCustomerRefundRequest(
                "REF-ADJUST",
                new DateOnly(2026, 2, 2),
                5m,
                81,
                82,
                97),
            CancellationToken.None);

        var afterRefund = await service.GetAsync(56, plan.Id, CancellationToken.None);
        Assert.Equal(paidInstallment.ScheduledAmount, afterRefund!.PaidAmount);
        Assert.Equal(49m, afterRefund.Installments.Sum(item => item.ScheduledAmount));
        Assert.Equal(paidInstallment.ScheduledAmount, afterRefund.Installments[0].PaidAmount);
        invoice = await db.SalesInvoices.SingleAsync(item => item.Id == 90);
        Assert.Equal(11m, invoice.CreditedTotal);
        Assert.Equal(5m, invoice.RefundedTotal);
        Assert.Equal(paidInstallment.ScheduledAmount, invoice.AllocatedTotal);
    }

    private static BillingService CreateService(AppDbContext db) =>
        new(db, new CurrentTenantStub(12, 34), null!);

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(12, 34));
    }

    private static async Task SeedBillDependenciesAsync(AppDbContext db)
    {
        db.AddRange(
            new Company
            {
                Id = 56,
                TenantId = 12,
                Code = "TEST",
                LegalName = "Test company",
                FunctionalCurrencyCode = "USD"
            },
            new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 },
            new Party { Id = 80, TenantId = 12, PartyNo = "SUP-1", DisplayName = "Supplier", IsSupplier = true },
            new FiscalYear
            {
                Id = 79,
                TenantId = 12,
                CompanyId = 56,
                StartsOn = new DateOnly(2026, 1, 1),
                EndsOn = new DateOnly(2026, 12, 31)
            },
            new AccountingPeriod
            {
                Id = 82,
                TenantId = 12,
                CompanyId = 56,
                FiscalYearId = 79,
                StartsOn = new DateOnly(2026, 1, 1),
                EndsOn = new DateOnly(2026, 12, 31)
            },
            new Journal
            {
                Id = 81,
                TenantId = 12,
                CompanyId = 56,
                Code = "PUR",
                Name = "Purchases",
                JournalType = "Purchase"
            },
            new AccountGroup
            {
                Id = 85,
                TenantId = 12,
                CompanyId = 56,
                Code = "EXP",
                Name = "Expenses",
                AccountType = "Expense",
                NormalBalance = "Debit"
            },
            new AccountGroup
            {
                Id = 86,
                TenantId = 12,
                CompanyId = 56,
                Code = "LIAB",
                Name = "Liabilities",
                AccountType = "Liability",
                NormalBalance = "Credit"
            },
            new ChartOfAccount
            {
                Id = 83,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 85,
                Code = "6000",
                Name = "Office expense"
            },
            new ChartOfAccount
            {
                Id = 84,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 86,
                Code = "2100",
                Name = "Payables"
            });
        await db.SaveChangesAsync();
    }

    private static async Task SeedCreditNoteInvoiceAsync(AppDbContext db)
    {
        db.AddRange(
            new Company
            {
                Id = 56,
                TenantId = 12,
                Code = "TEST",
                LegalName = "Test company",
                FunctionalCurrencyCode = "USD"
            },
            new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 },
            new Party
            {
                Id = 80,
                TenantId = 12,
                PartyNo = "CUST-1",
                DisplayName = "Customer",
                IsCustomer = true
            },
            new FiscalYear
            {
                Id = 79,
                TenantId = 12,
                CompanyId = 56,
                StartsOn = new DateOnly(2026, 1, 1),
                EndsOn = new DateOnly(2026, 12, 31)
            },
            new AccountingPeriod
            {
                Id = 82,
                TenantId = 12,
                CompanyId = 56,
                FiscalYearId = 79,
                StartsOn = new DateOnly(2026, 1, 1),
                EndsOn = new DateOnly(2026, 12, 31)
            },
            new Journal
            {
                Id = 81,
                TenantId = 12,
                CompanyId = 56,
                Code = "SAL",
                Name = "Sales",
                JournalType = "Sales"
            },
            new AccountGroup
            {
                Id = 94,
                TenantId = 12,
                CompanyId = 56,
                Code = "ASSET",
                Name = "Assets",
                AccountType = "Asset",
                NormalBalance = "Debit"
            },
            new AccountGroup
            {
                Id = 95,
                TenantId = 12,
                CompanyId = 56,
                Code = "REV",
                Name = "Revenue",
                AccountType = "Revenue",
                NormalBalance = "Credit"
            },
            new AccountGroup
            {
                Id = 96,
                TenantId = 12,
                CompanyId = 56,
                Code = "TAX",
                Name = "Tax liabilities",
                AccountType = "Liability",
                NormalBalance = "Credit"
            },
            new TaxJurisdiction { Id = 10, Code = "BD", CountryCode = "BD" },
            new TaxCategory { Id = 20, Code = "VAT", Name = "Value added tax" },
            new TaxCode
            {
                Id = 96,
                TenantId = 12,
                CompanyId = 56,
                JurisdictionId = 10,
                CategoryId = 20,
                Code = "VAT",
                TaxType = "VAT"
            },
            new ChartOfAccount
            {
                Id = 93,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 94,
                Code = "1200",
                Name = "Receivables"
            },
            new ChartOfAccount
            {
                Id = 97,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 94,
                Code = "1000",
                Name = "Cash"
            },
            new ChartOfAccount
            {
                Id = 92,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 95,
                Code = "4000",
                Name = "Revenue"
            },
            new ChartOfAccount
            {
                Id = 94,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 96,
                Code = "2200",
                Name = "Output tax"
            },
            new SalesInvoice
            {
                Id = 90,
                TenantId = 12,
                CompanyId = 56,
                CustomerId = 80,
                InvoiceNumber = "INV-1",
                InvoiceDate = new DateOnly(2026, 1, 1),
                DueDate = new DateOnly(2026, 2, 1),
                CurrencyCode = "USD",
                ExchangeRate = 1,
                NetTotal = 50,
                TaxTotal = 5,
                GrandTotal = 55,
                Status = "Posted",
                Lines =
                [
                    new SalesInvoiceLine
                    {
                        Id = 91,
                        TenantId = 12,
                        CompanyId = 56,
                        SalesInvoiceId = 90,
                        AccountId = 92,
                        TaxCodeId = 96,
                        Description = "Goods",
                        Quantity = 5,
                        UnitPrice = 10,
                        NetAmount = 50,
                        TaxRatePercent = 10,
                        TaxAmount = 5,
                        GrossAmount = 55
                    }
                ]
            });
        await db.SaveChangesAsync();
    }

    private sealed class CurrentTenantStub(long? tenantId, long? userId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId { get; } = userId;
    }
}
