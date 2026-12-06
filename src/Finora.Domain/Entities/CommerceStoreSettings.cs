namespace Finora.Domain.Entities;

public sealed class CommerceStoreSettings : TenantOwnedEntity
{
    public long Id { get; set; }
    public long CompanyId { get; set; }
    public required string StoreSlug { get; set; }
    public bool IsEnabled { get; set; }
    public bool CashOnDeliveryEnabled { get; set; } = true;
    public bool SslCommerzEnabled { get; set; }
    public bool StripeEnabled { get; set; }
    public bool TaxCalculationEnabled { get; set; } = true;
    public bool CouponsEnabled { get; set; } = true;
    public bool LoyaltyEnabled { get; set; } = true;
    public bool CustomerAccountsEnabled { get; set; } = true;
    public bool DeliveryMethodsEnabled { get; set; } = true;
    public string DeliveryMethodsJson { get; set; } = "[]";
    public string CouponsJson { get; set; } = "[]";
}
