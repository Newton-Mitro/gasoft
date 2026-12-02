namespace Gasoft.Domain.Entities;

public sealed class PosGatewayPayment : TenantOwnedEntity
{
    public long Id { get; set; }
    public long CompanyId { get; set; }
    public long? EcommerceOrderId { get; set; }
    public long UserId { get; set; }
    public required string TransactionId { get; set; }
    public string GatewayProvider { get; set; } = "SslCommerz";
    public required string Status { get; set; }
    public required string CurrencyCode { get; set; }
    public decimal Amount { get; set; }
    public required string CheckoutRequestJson { get; set; }
    public string? SaleResultJson { get; set; }
    public string? GatewayTransactionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
