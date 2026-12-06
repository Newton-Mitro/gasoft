using Finora.Application.Abstractions;

namespace Finora.Infrastructure.Persistence;

public sealed partial class StockMovementService : InventoryServiceBase, IStockMovementService
{
    public StockMovementService(AppDbContext db, ICurrentTenant currentTenant)
        : base(db, currentTenant)
    {
    }
}
