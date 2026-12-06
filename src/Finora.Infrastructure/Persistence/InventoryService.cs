using Finora.Application.Abstractions;
using Finora.Application.Inventory;
using Finora.Application.Common;
using Finora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Finora.Infrastructure.Persistence;

public sealed partial class InventoryService : InventoryServiceBase, IInventoryService
{
    private readonly IStockMovementService stockMovements;

    public InventoryService(
        AppDbContext db,
        ICurrentTenant currentTenant,
        IStockMovementService stockMovements)
        : base(db, currentTenant)
    {
        this.stockMovements = stockMovements;
    }
}
