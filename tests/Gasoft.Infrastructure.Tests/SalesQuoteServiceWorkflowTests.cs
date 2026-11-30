using Gasoft.Application.Abstractions;
using Gasoft.Application.Billing;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gasoft.Infrastructure.Tests;

public sealed class SalesQuoteServiceWorkflowTests
{
    [Fact]
    public async Task QuoteCanBeCreatedEditedAndAcceptedAfterSending()
    {
        await using var db = CreateContext();
        await SeedDependenciesAsync(db);
        var service = new SalesQuoteService(
            db, new CurrentTenantStub(12, 34), null!, null!, null!, NullLogger<SalesQuoteService>.Instance);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var validUntil = today.AddDays(30);

        var quote = await service.CreateQuoteAsync(
            56,
            new CreateSalesQuoteRequest(
                80,
                " quote-1 ",
                today,
                validUntil,
                "usd",
                1,
                [new CreateDocumentLineRequest(83, null, "Consulting", 2, 125m)]),
            CancellationToken.None);

        Assert.Equal("QUOTE-1", quote.QuoteNumber);
        Assert.Equal(250m, quote.GrandTotal);
        Assert.Equal("Draft", quote.Status);

        var edited = await service.UpdateQuoteAsync(
            56,
            quote.Id,
            new UpdateSalesQuoteRequest(
                80,
                "QUOTE-1",
                today,
                validUntil,
                "USD",
                1,
                [new CreateDocumentLineRequest(83, null, "Advisory", 3, 100m)]),
            CancellationToken.None);
        Assert.Equal(300m, edited!.GrandTotal);
        Assert.Equal("Advisory", Assert.Single(edited.Lines).Description);

        var cannotAcceptDraft = await Assert.ThrowsAsync<BillingConflictException>(() =>
            service.TransitionQuoteAsync(56, quote.Id, "accept", CancellationToken.None));
        Assert.Contains("Draft", cannotAcceptDraft.Message);

        var entity = await db.SalesQuotes.SingleAsync(item => item.Id == quote.Id);
        entity.Status = "Sent";
        await db.SaveChangesAsync();
        var accepted = await service.TransitionQuoteAsync(56, quote.Id, "accept", CancellationToken.None);

        Assert.Equal("Accepted", accepted!.Status);
        Assert.Equal(2, accepted.Revision);
        Assert.Equal("Accepted", (await service.GetQuoteAsync(56, quote.Id, CancellationToken.None))!.Status);
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(12, 34));
    }

    private static async Task SeedDependenciesAsync(AppDbContext db)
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
            new Party { Id = 80, TenantId = 12, PartyNo = "CUS-1", DisplayName = "Customer", IsCustomer = true },
            new AccountGroup
            {
                Id = 84,
                TenantId = 12,
                CompanyId = 56,
                Code = "REV",
                Name = "Revenue",
                AccountType = "Revenue",
                NormalBalance = "Credit"
            },
            new ChartOfAccount
            {
                Id = 83,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 84,
                Code = "4000",
                Name = "Service revenue"
            });
        await db.SaveChangesAsync();
    }

    private sealed class CurrentTenantStub(long? tenantId, long? userId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId { get; } = userId;
    }
}
