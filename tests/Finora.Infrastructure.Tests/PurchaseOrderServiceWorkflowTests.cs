using Finora.Application.Abstractions;
using Finora.Application.Inventory;
using Finora.Application.PurchaseOrders;
using Finora.Domain.Entities;
using Finora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Finora.Infrastructure.Tests;

public sealed class PurchaseOrderServiceWorkflowTests
{
    [Fact]
    public async Task PurchaseOrderCanBePlacedAndCancelledWithRevisionTransitions()
    {
        await using var db = CreateContext();
        await SeedDependenciesAsync(db);
        var service = new PurchaseOrderService(db, new CurrentTenantStub(12, 34), null!);

        var order = await service.CreateAsync(
            56,
            new PurchaseOrderRequest(
                80,
                81,
                " po-1 ",
                new DateOnly(2026, 6, 1),
                new DateOnly(2026, 6, 15),
                "usd",
                1,
                [new PurchaseOrderLineRequest(82, "  Replacement parts ", 4, 12.5m)]),
            CancellationToken.None);

        Assert.Equal("PO-1", order!.OrderNumber);
        Assert.Equal("Draft", order.Status);
        Assert.Equal("Replacement parts", Assert.Single(order.Lines).Description);
        Assert.Equal(0, order.Revision);

        var placed = await service.PlaceOrderAsync(
            56, order.Id, new PurchaseOrderRevisionRequest(order.Revision), CancellationToken.None);
        Assert.Equal("Ordered", placed!.Status);
        Assert.Equal(1, placed.Revision);

        await Assert.ThrowsAsync<PurchaseOrderConflictException>(() =>
            service.PlaceOrderAsync(
                56, order.Id, new PurchaseOrderRevisionRequest(order.Revision), CancellationToken.None));

        var cancelled = await service.CancelAsync(
            56, order.Id, new PurchaseOrderRevisionRequest(placed.Revision), CancellationToken.None);
        Assert.Equal("Cancelled", cancelled!.Status);
        Assert.Equal(2, cancelled.Revision);
        Assert.Equal("Cancelled", (await service.GetOrderAsync(56, order.Id, CancellationToken.None))!.Status);
    }

    [Fact]
    public async Task PurchaseOrderGeneratesNumberWhenNoneIsProvided()
    {
        await using var db = CreateContext();
        await SeedDependenciesAsync(db);
        var service = new PurchaseOrderService(db, new CurrentTenantStub(12, 34), null!);

        var order = await service.CreateAsync(
            56,
            new PurchaseOrderRequest(
                80,
                81,
                " ",
                new DateOnly(2026, 6, 1),
                null,
                "USD",
                1,
                [new PurchaseOrderLineRequest(82, "Parts", 1, 12.5m)]),
            CancellationToken.None);

        Assert.Matches("^PO-[A-F0-9]{32}$", order!.OrderNumber);
    }

    [Fact]
    public async Task PurchaseOrderRejectsInvalidLineAndDoesNotPersistDraft()
    {
        await using var db = CreateContext();
        await SeedDependenciesAsync(db);
        var service = new PurchaseOrderService(db, new CurrentTenantStub(12, 34), null!);

        var exception = await Assert.ThrowsAsync<PurchaseOrderValidationException>(() =>
            service.CreateAsync(
                56,
                new PurchaseOrderRequest(
                    80,
                    81,
                    "PO-BAD",
                    new DateOnly(2026, 6, 1),
                    null,
                    "USD",
                    1,
                    [new PurchaseOrderLineRequest(82, "Parts", 0, 12.5m)]),
                CancellationToken.None));

        Assert.Contains("lines[0].quantity", exception.Errors.Keys);
        Assert.Empty(await db.PurchaseOrders.ToListAsync());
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
            new Party { Id = 80, TenantId = 12, PartyNo = "SUP-1", DisplayName = "Supplier", IsSupplier = true },
            new Warehouse { Id = 81, TenantId = 12, CompanyId = 56, Code = "MAIN", Name = "Main" },
            new Item
            {
                Id = 82,
                TenantId = 12,
                CategoryId = 83,
                BaseUnitCode = "EA",
                Sku = "PART-1",
                Name = "Replacement part",
                CostingMethod = "FIFO"
            });
        await db.SaveChangesAsync();
    }

    private sealed class CurrentTenantStub(long? tenantId, long? userId) : ICurrentTenant
    {
        public long? TenantId { get; } = tenantId;
        public long? UserId { get; } = userId;
    }
}
