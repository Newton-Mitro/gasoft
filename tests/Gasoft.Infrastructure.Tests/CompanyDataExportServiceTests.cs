using System.IO.Compression;
using System.Text.Json;
using Gasoft.Application.Abstractions;
using Gasoft.Domain.Entities;
using Gasoft.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Gasoft.Infrastructure.Tests;

public sealed class CompanyDataExportServiceTests
{
    [Fact]
    public async Task ExportContainsOnlyTheRequestedCompanyData()
    {
        await using var db = CreateContext();
        db.Companies.AddRange(
            CreateCompany(56, 12, "ACME"),
            CreateCompany(57, 12, "NORTH"),
            CreateCompany(58, 13, "OTHER"));
        db.PosGatewayPayments.AddRange(
            CreatePayment(12, 56, "TX-ACME"),
            CreatePayment(12, 57, "TX-NORTH"),
            CreatePayment(13, 58, "TX-OTHER"));
        await db.SaveChangesAsync();

        var export = await new CompanyDataExportService(db).ExportAsync(56, CancellationToken.None);

        Assert.NotNull(export);
        Assert.EndsWith(".zip", export.FileName);
        using var archive = new ZipArchive(new MemoryStream(export.Content), ZipArchiveMode.Read);
        var companyTableName = db.Model.FindEntityType(typeof(Company))!.GetTableName()!;
        var paymentTableName = db.Model.FindEntityType(typeof(PosGatewayPayment))!.GetTableName()!;
        using var companies = await ReadJsonArrayAsync(archive, $"data/{companyTableName}.json");
        var exportedCompanies = companies.RootElement.EnumerateArray().ToArray();
        Assert.Single(exportedCompanies);
        Assert.Equal(56, exportedCompanies[0].GetProperty("id").GetInt64());

        using var payments = await ReadJsonArrayAsync(archive, $"data/{paymentTableName}.json");
        var transactionIds = payments.RootElement.EnumerateArray()
            .Select(item => item.GetProperty("transactionId").GetString()!)
            .ToArray();
        Assert.Equal(["TX-ACME"], transactionIds);

        var manifest = archive.GetEntry("manifest.json");
        Assert.NotNull(manifest);
    }

    [Fact]
    public async Task ExportReturnsNullWhenTenantOrCompanyIsUnavailable()
    {
        await using var db = CreateContext();
        db.Companies.Add(CreateCompany(56, 13, "OTHER"));
        await db.SaveChangesAsync();

        var service = new CompanyDataExportService(db);

        Assert.Null(await service.ExportAsync(56, CancellationToken.None));
        Assert.Null(await service.ExportAsync(57, CancellationToken.None));
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub());
    }

    private static Company CreateCompany(long id, long tenantId, string code) => new()
    {
        Id = id,
        TenantId = tenantId,
        Code = code,
        LegalName = $"{code} Ltd",
        FunctionalCurrencyCode = "BDT"
    };

    private static PosGatewayPayment CreatePayment(long tenantId, long companyId, string transactionId) => new()
    {
        TenantId = tenantId,
        CompanyId = companyId,
        UserId = 1,
        TransactionId = transactionId,
        Status = "Initiated",
        CurrencyCode = "BDT",
        Amount = 100,
        CheckoutRequestJson = "{}",
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };

    private static async Task<JsonDocument> ReadJsonArrayAsync(ZipArchive archive, string entryName)
    {
        var entry = archive.GetEntry(entryName);
        Assert.NotNull(entry);
        await using var stream = entry.Open();
        return await JsonDocument.ParseAsync(stream);
    }

    private sealed class CurrentTenantStub : ICurrentTenant
    {
        public long? TenantId => 12;
        public long? UserId => 34;
    }
}
