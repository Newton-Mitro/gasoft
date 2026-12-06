namespace Finora.Domain.Entities;

public sealed class LoyaltyPointTransaction : TenantOwnedEntity
{
    public long Id { get; set; }
    public long CompanyId { get; set; }
    public long PartyId { get; set; }
    public long SalesInvoiceId { get; set; }
    public required string Type { get; set; }
    public long Points { get; set; }
    public decimal CurrencyAmount { get; set; }
    public DateOnly TransactionDate { get; set; }
}
