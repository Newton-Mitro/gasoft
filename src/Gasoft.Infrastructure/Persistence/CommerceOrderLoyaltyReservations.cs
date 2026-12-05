using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Gasoft.Infrastructure.Persistence;

internal static class CommerceOrderLoyaltyReservations
{
    public static async Task<Dictionary<long, long>> GetReservedPointsByPartyAsync(
        AppDbContext db,
        long tenantId,
        long companyId,
        IReadOnlyCollection<long> partyIds,
        CancellationToken cancellationToken,
        long? excludedOrderId = null)
    {
        if (partyIds.Count == 0) return [];

        var orders = db.CommerceOrders
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order =>
                order.TenantId == tenantId &&
                order.CompanyId == companyId &&
                partyIds.Contains(order.PartyId) &&
                order.SalesInvoiceId == null &&
                (order.Status == "PendingPayment" || order.Status == "Confirmed"));
        if (excludedOrderId.HasValue)
            orders = orders.Where(order => order.Id != excludedOrderId.Value);

        var checkouts = await orders
            .Select(order => new { order.PartyId, order.CheckoutRequestJson })
            .ToListAsync(cancellationToken);

        return checkouts
            .GroupBy(order => order.PartyId)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(order => ReadReservedPoints(order.CheckoutRequestJson)));
    }

    private static long ReadReservedPoints(string checkoutRequestJson)
    {
        using var document = JsonDocument.Parse(checkoutRequestJson);
        var root = document.RootElement;
        if (!root.TryGetProperty("pointsToRedeem", out var points) &&
            !root.TryGetProperty("PointsToRedeem", out points))
            return 0;
        if (points.ValueKind != JsonValueKind.Number ||
            !points.TryGetInt64(out var reservedPoints) ||
            reservedPoints < 0)
            throw new InvalidOperationException("A commerce order has an invalid loyalty points reservation.");
        return reservedPoints;
    }
}
