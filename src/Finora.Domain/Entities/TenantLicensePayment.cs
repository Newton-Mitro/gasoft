namespace Finora.Domain.Entities;

public sealed class TenantLicensePayment
{
    public long Id { get; set; }
    public long TenantId { get; set; }
    public long UserId { get; set; }
    public required string TransactionId { get; set; }
    public required string PlanCode { get; set; }
    public required string BillingTerm { get; set; }
    public decimal Amount { get; set; }
    public required string CurrencyCode { get; set; }
    public required string Status { get; set; }
    public string? GatewayTransactionId { get; set; }
    public string? ValidationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
