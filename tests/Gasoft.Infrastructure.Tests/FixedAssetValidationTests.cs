using Gasoft.Application.Abstractions;
using Gasoft.Application.FixedAssets;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Gasoft.Infrastructure.Tests;

public sealed class FixedAssetValidationTests
{
    [Fact]
    public async Task CreateReturnsValidationErrorsForIndividualAssetFields()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        await using var db = new AppDbContext(options, new CurrentTenantStub(12));
        db.Companies.Add(new Company
        {
            Id = 56,
            TenantId = 12,
            Code = "TEST",
            LegalName = "Test company",
            FunctionalCurrencyCode = "USD"
        });
        await db.SaveChangesAsync();
        var service = new FixedAssetService(db, new CurrentTenantStub(12));

        var exception = await Assert.ThrowsAsync<FixedAssetValidationException>(() =>
            service.CreateAsync(
                56,
                new CreateFixedAssetRequest(
                    " ",
                    "",
                    new string('x', 501),
                    new DateOnly(2026, 3, 1),
                    new DateOnly(2026, 1, 1),
                    0,
                    -1,
                    0,
                    1,
                    1,
                    1,
                    2,
                    3,
                    4),
                CancellationToken.None));

        Assert.Equal(
            [
                "acquisitionCost",
                "assetNumber",
                "description",
                "inServiceDate",
                "name",
                "residualValue",
                "usefulLifeMonths"
            ],
            exception.Errors.Keys.Order());
    }

    private sealed class CurrentTenantStub(long? tenantId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId => 34;
    }
}
