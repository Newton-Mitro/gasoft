using Finora.Application.Abstractions;
using Finora.Application.Inventory;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class InventoryCatalogAndCountWorkflowTests
{
    [Fact]
    public async Task CatalogItemAndInventoryCountAdjustmentPersistExpectedStockAndJournal()
    {
        await using var db = CreateContext();
        await SeedDependenciesAsync(db);
        var tenant = new CurrentTenantStub(12, 34);
        var movementService = new StockMovementService(db, tenant);
        var service = new InventoryService(db, tenant, movementService);

        var category = await service.CreateCategoryAsync(
            new CreateItemCategoryRequest(" tools ", " Hand tools "), CancellationToken.None);
        var variantOptions = new[] { new ItemVariantOptionDto("Size", ["S", "M"]) };
        var item = await service.CreateCompanyItemAsync(
            56,
            new CreateItemRequest(
                category.Id,
                " hammer-1 ",
                " Hammer ",
                "ea",
                "fifo",
                19.99m,
                "A steel claw hammer.",
                variantOptions),
            CancellationToken.None);
        var warehouse = await service.CreateWarehouseAsync(
            56, new CreateWarehouseRequest(" main ", " Main "), CancellationToken.None);
        Assert.Equal("TOOLS", category.Code);
        Assert.Equal("HAMMER-1", item.Sku);
        Assert.Equal(19.99m, item.UnitSellingPrice);
        Assert.Equal("A steel claw hammer.", item.Description);
        AssertSizeVariant(item.VariantOptions);
        var companyItems = await service.GetCompanyItemsAsync(56, CancellationToken.None);
        AssertSizeVariant(Assert.Single(companyItems).VariantOptions);
        Assert.Equal("A steel claw hammer.", await db.Items.Select(value => value.Description).SingleAsync());
        var imageItem = await service.SetCompanyItemImageUrlAsync(
            56, item.Id, $"/api/v1/items/{item.Id}/image/photo.png", CancellationToken.None);
        Assert.Equal($"/api/v1/items/{item.Id}/image/photo.png", imageItem?.ImageUrl);

        var otherCategory = await service.CreateCategoryAsync(
            new CreateItemCategoryRequest(" office ", " Office "), CancellationToken.None);
        await service.CreateCompanyItemAsync(
            56,
            new CreateItemRequest(otherCategory.Id, "paper-1", "Copy Paper", "ea", "fifo", 3m, "A4 sheets for printing."),
            CancellationToken.None);
        var filteredItems = await service.GetCompanyItemsPageAsync(
            56, 1, 25, CancellationToken.None, category.Id, "claw");
        Assert.Equal(item.Id, Assert.Single(filteredItems.Items).Id);
        AssertSizeVariant(filteredItems.Items.Single().VariantOptions);
        Assert.Empty((await service.GetCompanyItemsPageAsync(
            56, 1, 25, CancellationToken.None, category.Id, "paper")).Items);
        var updatedItem = await service.UpdateCompanyItemAsync(
            56,
            item.Id,
            new UpdateItemRequest(
                category.Id, item.Sku, item.Name, item.BaseUnitCode, item.CostingMethod,
                item.UnitSellingPrice, "Updated hammer description."),
            CancellationToken.None);
        Assert.Equal("Updated hammer description.", updatedItem?.Description);
        var invalidDescription = await Assert.ThrowsAsync<InventoryValidationException>(() =>
            service.UpdateCompanyItemAsync(
                56,
                item.Id,
                new UpdateItemRequest(
                    category.Id, item.Sku, item.Name, item.BaseUnitCode, item.CostingMethod,
                    item.UnitSellingPrice, new string('x', 2001)),
                CancellationToken.None));
        Assert.Contains("description", invalidDescription.Errors.Keys);

        var count = await service.CreateCountAsync(
            56,
            new CreateInventoryCountRequest(
                warehouse.Id,
                " cnt-1 ",
                new DateOnly(2026, 6, 15),
                [new CountInventoryItemRequest(item.Id, 3, 4m)]),
            CancellationToken.None);
        var line = Assert.Single(count.Items);
        Assert.Equal(0m, line.SystemQuantity);
        Assert.Equal(3m, line.CountedQuantity);

        var posted = await service.PostCountAsync(
            56,
            count.Id,
            new PostInventoryCountRequest(81, 82, 83, 84),
            CancellationToken.None);

        Assert.Equal("Posted", posted!.Status);
        Assert.NotNull(posted.JournalEntryId);
        var movement = await db.StockMovements.SingleAsync();
        Assert.Equal(3m, movement.QuantityIn);
        Assert.Equal(12m, movement.TotalCost);
        var layer = await db.InventoryValuationLayers.SingleAsync();
        Assert.Equal(3m, layer.RemainingQuantity);
        Assert.Equal(4m, layer.UnitCost);
        var entry = await db.JournalEntries.Include(value => value.Lines).SingleAsync();
        Assert.Equal(12m, entry.TotalDebit);
        Assert.Equal(12m, entry.TotalCredit);

        var duplicateItems = await Assert.ThrowsAsync<InventoryValidationException>(() =>
            service.CreateCountAsync(
                56,
                new CreateInventoryCountRequest(
                    warehouse.Id,
                    "CNT-2",
                    new DateOnly(2026, 6, 15),
                    [new CountInventoryItemRequest(item.Id, 1, 4m), new CountInventoryItemRequest(item.Id, 2, 4m)]),
                CancellationToken.None));
        Assert.Contains("items", duplicateItems.Errors.Keys);
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new AppDbContext(options, new CurrentTenantStub(12, 34));
    }

    private static void AssertSizeVariant(IReadOnlyList<ItemVariantOptionDto>? options)
    {
        var option = Assert.Single(options!);
        Assert.Equal("Size", option.Name);
        Assert.Equal(new[] { "S", "M" }, option.Values);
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
            new TaxCategory { Id = 1001, Code = "STANDARD", Name = "Standard taxable" },
            new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 },
            new UnitOfMeasure { Code = "EA", Name = "Each", DecimalPlaces = 0 },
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
                Code = "INV",
                Name = "Inventory",
                JournalType = "General"
            },
            new AccountGroup
            {
                Id = 85,
                TenantId = 12,
                CompanyId = 56,
                Code = "ASSET",
                Name = "Assets",
                AccountType = "Asset",
                NormalBalance = "Debit"
            },
            new AccountGroup
            {
                Id = 86,
                TenantId = 12,
                CompanyId = 56,
                Code = "EXP",
                Name = "Expenses",
                AccountType = "Expense",
                NormalBalance = "Debit"
            },
            new ChartOfAccount
            {
                Id = 83,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 85,
                Code = "1200",
                Name = "Inventory"
            },
            new ChartOfAccount
            {
                Id = 84,
                TenantId = 12,
                CompanyId = 56,
                AccountGroupId = 86,
                Code = "6100",
                Name = "Count adjustment"
            });
        await db.SaveChangesAsync();
    }

    private sealed class CurrentTenantStub(long? tenantId, long? userId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId { get; } = userId;
    }
}
