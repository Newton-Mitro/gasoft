using System.Reflection;
using Finora.Application.Abstractions;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Finora.Infrastructure.Tests;

public sealed class SalesInvoicePageTests
{
    [PostgreSqlFact]
    public async Task InvoicePageWorksAfterRepairingMissingCreditTotalColumns()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        await using (var seed = database.CreateContext(new CurrentTenantStub(12, 34)))
        {
            seed.Tenants.Add(new Tenant { Id = 12, Name = "Test tenant", Slug = "test-tenant" });
            var invoice = new SalesInvoice
            {
                Id = 90,
                TenantId = 12,
                CompanyId = 56,
                CustomerId = 78,
                InvoiceNumber = "INV-1",
                InvoiceDate = new DateOnly(2026, 1, 1),
                DueDate = new DateOnly(2026, 1, 15),
                CurrencyCode = "USD",
                ExchangeRate = 1,
                NetTotal = 100,
                GrandTotal = 100,
                Status = "Posted"
            };
            seed.Companies.Add(new Company
            {
                Id = 56,
                TenantId = 12,
                Code = "TEST",
                LegalName = "Test company",
                FunctionalCurrencyCode = "USD"
            });
            seed.Parties.Add(new Party
            {
                Id = 78,
                TenantId = 12,
                PartyNo = "C-1",
                DisplayName = "Customer",
                IsCustomer = true
            });
            seed.SalesInvoices.Add(invoice);
            seed.SalesCreditNotes.Add(new SalesCreditNote
            {
                Id = 91,
                TenantId = 12,
                CompanyId = 56,
                SalesInvoiceId = invoice.Id,
                SalesInvoice = invoice,
                CreditNoteNumber = "CN-1",
                CreditNoteDate = new DateOnly(2026, 1, 10),
                Reason = "Returned item",
                NetTotal = 25,
                GrandTotal = 25,
                Status = "Posted"
            });
            await seed.SaveChangesAsync();

            await seed.Database.ExecuteSqlRawAsync("""
                ALTER TABLE "SalesInvoices" DROP CONSTRAINT "CK_SalesInvoices_Totals";
                ALTER TABLE "SalesInvoices"
                    DROP COLUMN "CreditedTotal",
                    DROP COLUMN "RefundedTotal";
                DELETE FROM "__EFMigrationsHistory"
                WHERE "MigrationId" = '20261129122500_RepairSalesInvoiceCreditTotals';
                """);
            await seed.Database.MigrateAsync();
        }

        await using var db = database.CreateContext(new CurrentTenantStub(12, 34));
        var service = new BillingService(
            db,
            new CurrentTenantStub(12, 34),
            DispatchProxy.Create<IInventoryService, UnusedInventoryService>());
        var result = await service.GetInvoicesPageAsync(56, 1, 25, CancellationToken.None);

        var item = Assert.Single(result.Items);
        Assert.Equal("INV-1", item.InvoiceNumber);
        Assert.Equal(25m, item.CreditedTotal);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(1, result.Page);
    }

    private sealed class PostgresTestDatabase(string connectionString, string schema) : IAsyncDisposable
    {
        private readonly string schemaConnectionString = new NpgsqlConnectionStringBuilder(connectionString)
        {
            SearchPath = schema
        }.ConnectionString;

        public static async Task<PostgresTestDatabase> CreateAsync()
        {
            var connectionString = Environment.GetEnvironmentVariable("FINORA_TEST_POSTGRES")
                ?? throw new InvalidOperationException(
                    "PostgreSQL integration tests require the FINORA_TEST_POSTGRES connection string.");
            var schema = $"finora_page_test_{Guid.NewGuid():N}";
            var database = new PostgresTestDatabase(connectionString, schema);
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE SCHEMA \"{schema}\"";
            await command.ExecuteNonQueryAsync();
            try
            {
                await using var context = database.CreateContext(new CurrentTenantStub(null, null));
                await context.Database.MigrateAsync();
                return database;
            }
            catch
            {
                await database.DisposeAsync();
                throw;
            }
        }

        public AppDbContext CreateContext(ICurrentTenant currentTenant)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(schemaConnectionString)
                .Options;
            return new AppDbContext(options, currentTenant);
        }

        public async ValueTask DisposeAsync()
        {
            await using var connection = new NpgsqlConnection(schemaConnectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE";
            await command.ExecuteNonQueryAsync();
        }
    }

    private sealed class PostgreSqlFactAttribute : FactAttribute
    {
        public PostgreSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("FINORA_TEST_POSTGRES")))
                Skip = "Set FINORA_TEST_POSTGRES to run PostgreSQL integration tests.";
        }
    }

    private sealed class CurrentTenantStub(long? tenantId, long? userId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId { get; } = userId;
    }

    public class UnusedInventoryService : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new NotSupportedException("The invoice page does not use inventory services.");
    }
}
