namespace Gasoft.Domain.Entities;

public sealed class CommerceOrder : TenantOwnedEntity
{
    public long Id { get; set; }
    public long CompanyId { get; set; }
    public long PartyId { get; set; }
    public long? SalesInvoiceId { get; set; }
    public required string StoreSlug { get; set; }
    public required string OrderNumber { get; set; }
    public required string Status { get; set; }
    public required string PaymentMethod { get; set; }
    public required string PaymentStatus { get; set; }
    public required string CustomerName { get; set; }
    public required string CustomerEmail { get; set; }
    public required string CustomerPhone { get; set; }
    public required string AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public required string City { get; set; }
    public string? Region { get; set; }
    public string? PostalCode { get; set; }
    public required string CountryCode { get; set; }
    public required string CurrencyCode { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal ShippingTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public string TaxBreakdownJson { get; set; } = "[]";
    public decimal GrandTotal { get; set; }
    public required string DeliveryMethod { get; set; }
    public string? CouponCode { get; set; }
    public required string LinesJson { get; set; }
    public required string CheckoutRequestJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? FulfilledAt { get; set; }
}
