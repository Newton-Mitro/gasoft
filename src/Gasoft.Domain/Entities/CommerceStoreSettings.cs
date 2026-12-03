namespace Gasoft.Domain.Entities;

public sealed class CommerceStoreSettings : TenantOwnedEntity
{
    public long Id { get; set; }
    public long CompanyId { get; set; }
    public required string StoreSlug { get; set; }
    public bool IsEnabled { get; set; }
    public bool CashOnDeliveryEnabled { get; set; } = true;
    public bool SslCommerzEnabled { get; set; }
    public bool StripeEnabled { get; set; }
    public string DeliveryMethodsJson { get; set; } = "[]";
    public string CouponsJson { get; set; } = "[]";
}
