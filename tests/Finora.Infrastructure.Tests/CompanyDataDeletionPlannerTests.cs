using Finora.Application.Abstractions;
using Finora.Application.Companies;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class CompanyDataDeletionPlannerTests
{
    [Fact]
    public async Task CreateStatements_deletes_dependents_before_company_and_preserves_shared_records()
    {
        await using var db = CreateDbContext();
        var statements = CompanyDataDeletionPlanner.CreateStatements(db.Model);
        var taxRateTable = db.Model.FindEntityType(typeof(TaxRate))!.GetTableName()!;
        var taxCodeTable = db.Model.FindEntityType(typeof(TaxCode))!.GetTableName()!;
        var companyTable = db.Model.FindEntityType(typeof(Company))!.GetTableName()!;
        var taxRateIndex = FindDeleteIndex(statements, taxRateTable);
        var taxCodeIndex = FindDeleteIndex(statements, taxCodeTable);
        var companyIndex = FindDeleteIndex(statements, companyTable);

        Assert.True(taxRateIndex >= 0);
        Assert.True(taxCodeIndex >= 0);
        Assert.True(taxRateIndex < taxCodeIndex);
        Assert.True(companyIndex > taxCodeIndex);
        Assert.Equal(companyIndex, statements.Count - 1);
        Assert.DoesNotContain(statements, statement => statement.Sql.Contains("DELETE FROM \"Parties\"", StringComparison.Ordinal));
        Assert.DoesNotContain(statements, statement => statement.Sql.Contains("DELETE FROM \"AuditLogs\"", StringComparison.Ordinal));
        Assert.All(statements, statement =>
        {
            Assert.Contains("@tenantId", statement.Sql, StringComparison.Ordinal);
            Assert.Contains("@companyId", statement.Sql, StringComparison.Ordinal);
        });
        var restrictiveSelfReferences = db.Model.GetEntityTypes()
            .Where(entityType => entityType.GetForeignKeys().Any(foreignKey =>
                foreignKey.PrincipalEntityType == entityType &&
                foreignKey.DeleteBehavior is not (DeleteBehavior.Cascade or DeleteBehavior.SetNull)))
            .Select(entityType => entityType.GetTableName()!)
            .Distinct()
            .ToArray();
        Assert.NotEmpty(restrictiveSelfReferences);
        foreach (var tableName in restrictiveSelfReferences)
        {
            var statement = statements.Single(item => item.Sql.Contains(
                $"DELETE FROM \"{tableName}\"",
                StringComparison.Ordinal));
            Assert.True(statement.RepeatUntilNoRowsAffected);
            Assert.Contains("NOT EXISTS", statement.Sql, StringComparison.Ordinal);
        }
        foreach (var foreignKey in db.Model.GetEntityTypes().SelectMany(entityType => entityType.GetForeignKeys()))
        {
            if (foreignKey.DeclaringEntityType == foreignKey.PrincipalEntityType)
                continue;

            var dependentIndex = FindDeleteIndex(statements, foreignKey.DeclaringEntityType.GetTableName() ?? string.Empty);
            var principalIndex = FindDeleteIndex(statements, foreignKey.PrincipalEntityType.GetTableName() ?? string.Empty);
            if (dependentIndex >= 0 && principalIndex >= 0)
                Assert.True(
                    dependentIndex < principalIndex,
                    $"{foreignKey.DeclaringEntityType.Name} must be deleted before {foreignKey.PrincipalEntityType.Name}.");
        }
    }

    [Fact]
    public async Task DeleteCompanyAsync_rejects_deleting_the_last_company()
    {
        await using var db = CreateDbContext();
        db.Companies.Add(new Company
        {
            TenantId = 12,
            Code = "ONLY",
            LegalName = "Only Company",
            FunctionalCurrencyCode = "USD"
        });
        await db.SaveChangesAsync();
        var currentTenant = new CurrentTenantStub();
        var service = new CompanyAdministrationService(
            db, currentTenant, TenantLicenseTestData.CreateService(db, currentTenant));

        var exception = await Assert.ThrowsAsync<CompanyConflictException>(() =>
            service.DeleteCompanyAsync(1, CancellationToken.None));

        Assert.Contains("last company", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Single(await db.Companies.ToListAsync());
    }

    private static int FindDeleteIndex(IReadOnlyList<CompanyDataDeleteStatement> statements, string tableName) =>
        statements.ToList().FindIndex(statement =>
            statement.Sql.Contains($"DELETE FROM \"{tableName}\"", StringComparison.Ordinal));

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub());
    }

    private sealed class CurrentTenantStub : ICurrentTenant
    {
        public long? TenantId => 12;
        public long? UserId => 1;
    }
}
