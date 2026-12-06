using Finora.Application.Billing;
using Finora.Application.Inventory;

namespace Finora.Application.Ecommerce;

public sealed record UpdateCommerceStoreSettingsRequest(
    string StoreSlug,
    bool IsEnabled,
    bool CashOnDeliveryEnabled,
    bool SslCommerzEnabled,
    bool StripeEnabled,
    IReadOnlyList<CommerceDeliveryMethodDto>? DeliveryMethods = null,
    IReadOnlyList<CommerceCouponDto>? Coupons = null,
    bool? TaxCalculationEnabled = null,
    bool? CouponsEnabled = null,
    bool? LoyaltyEnabled = null,
    bool? CustomerAccountsEnabled = null,
    bool? DeliveryMethodsEnabled = null);

public sealed record CommerceDeliveryMethodDto(string Name, decimal Charge);

public sealed record CommerceCouponDto(
    string Code,
    string DiscountType,
    decimal DiscountValue,
    DateOnly? ExpiresOn = null,
    decimal MinimumSubtotal = 0,
    int? UsageLimit = null);

public sealed record CommerceStoreSettingsDto(
    long CompanyId,
    string CompanyName,
    string StoreSlug,
    string CurrencyCode,
    bool IsEnabled,
    bool CashOnDeliveryEnabled,
    bool SslCommerzEnabled,
    bool StripeEnabled,
    IReadOnlyList<CommerceDeliveryMethodDto> DeliveryMethods,
    IReadOnlyList<CommerceCouponDto> Coupons)
{
    public bool TaxCalculationEnabled { get; init; } = true;
    public bool CouponsEnabled { get; init; } = true;
    public bool LoyaltyEnabled { get; init; } = true;
    public bool CustomerAccountsEnabled { get; init; } = true;
    public bool DeliveryMethodsEnabled { get; init; } = true;
}

public sealed record PublicStoreDto(
    string StoreSlug,
    string StoreName,
    string CurrencyCode,
    bool CashOnDeliveryEnabled,
    bool SslCommerzEnabled,
    bool StripeEnabled,
    IReadOnlyList<PublicStoreProductDto> Products,
    string? LogoUrl = null,
    IReadOnlyList<CommerceDeliveryMethodDto>? DeliveryMethods = null,
    string? HomeCountryCode = null)
{
    public bool TaxCalculationEnabled { get; init; } = true;
    public bool CouponsEnabled { get; init; } = true;
    public bool LoyaltyEnabled { get; init; } = true;
    public bool CustomerAccountsEnabled { get; init; } = true;
    public bool DeliveryMethodsEnabled { get; init; } = true;
}

public sealed record PublicStoreProductDto(
    long Id,
    string Sku,
    string Name,
    string UnitCode,
    decimal UnitPrice,
    string CurrencyCode,
    string? ImageUrl = null,
    long CategoryId = 0,
    string CategoryName = "",
    string? Description = null,
    decimal Popularity = 0,
    IReadOnlyList<ItemVariantOptionDto>? VariantOptions = null);

public sealed record CreateCommerceOrderRequest(
    string? CustomerName,
    string? Email,
    string? Phone,
    string? AddressLine1,
    string? AddressLine2,
    string? City,
    string? Region,
    string? PostalCode,
    string? CountryCode,
    string? PaymentMethod,
    IReadOnlyList<CreateCommerceOrderLineRequest>? Lines,
    string? DeliveryMethod = null,
    string? CouponCode = null,
    decimal? ExpectedGrandTotal = null,
    long PointsToRedeem = 0);

public sealed record CreateCommerceOrderLineRequest(
    long ProductId,
    decimal Quantity,
    IReadOnlyDictionary<string, string>? VariantOptions = null);

public sealed record CommerceCheckoutQuoteRequest(
    string? CountryCode,
    string? Region,
    string? DeliveryMethod,
    string? CouponCode,
    IReadOnlyList<CreateCommerceOrderLineRequest>? Lines,
    long PointsToRedeem = 0);

public sealed record CommerceCheckoutQuoteDto(
    string CurrencyCode,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal ShippingTotal,
    decimal TaxTotal,
    decimal GrandTotal,
    string DeliveryMethod,
    string? CouponCode,
    IReadOnlyList<TaxComponentDto> TaxComponents)
{
    public long AvailablePoints { get; init; }
    public long PointsRedeemed { get; init; }
    public decimal PointsRedemptionAmount { get; init; }
    public long PointsEarned { get; init; }
    public long MaxRedeemablePoints { get; init; }
}

public sealed record StoreCustomerLoyaltyBalanceDto(long AvailablePoints);

public sealed record RegisterStoreCustomerRequest(string? DisplayName, string? Email, string? Password);

public sealed record StoreCustomerLoginRequest(string? Email, string? Password);

public sealed record StoreCustomerEmailTokenRequest(string? Email, string? Token);

public sealed record StoreCustomerEmailRequest(string? Email);

public sealed record StoreCustomerPasswordResetRequest(string? Email, string? Token, string? NewPassword);

public sealed record UpdateStoreCustomerProfileRequest(string? Phone);

public sealed record StoreCustomerSessionDto(string AccessToken, string Email, string DisplayName, string Phone)
{
    public string? ProfileImageUrl { get; init; }
}

public sealed record StoreCustomerRegistrationResult(string Message, StoreCustomerSessionDto? Session);

public sealed record StoreCustomerOrderDto(
    string OrderNumber,
    string Status,
    string PaymentMethod,
    string PaymentStatus,
    string CurrencyCode,
    decimal GrandTotal,
    DateTimeOffset CreatedAt,
    IReadOnlyList<CommerceOrderLineDto> Lines,
    decimal DiscountTotal = 0,
    decimal ShippingTotal = 0,
    string? DeliveryMethod = null,
    string? CouponCode = null,
    IReadOnlyList<TaxComponentDto>? TaxComponents = null);

public sealed record CommerceOrderLineDto(
    long ProductId,
    string Sku,
    string Name,
    decimal Quantity,
    decimal UnitPrice,
    decimal Total,
    IReadOnlyDictionary<string, string>? VariantOptions = null);

public sealed record PublicCommerceOrderDto(
    string StoreSlug,
    string OrderNumber,
    string Status,
    string PaymentMethod,
    string PaymentStatus,
    string CurrencyCode,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal ShippingTotal,
    decimal TaxTotal,
    decimal GrandTotal,
    IReadOnlyList<CommerceOrderLineDto> Lines,
    string? GatewayUrl,
    string? DeliveryMethod = null,
    string? CouponCode = null,
    IReadOnlyList<TaxComponentDto>? TaxComponents = null);

public sealed record CommerceOrderAdminDto(
    long Id,
    string OrderNumber,
    string Status,
    string PaymentMethod,
    string PaymentStatus,
    string CustomerName,
    string CustomerEmail,
    string CustomerPhone,
    string AddressLine1,
    string? AddressLine2,
    string City,
    string? Region,
    string? PostalCode,
    string CountryCode,
    string CurrencyCode,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal ShippingTotal,
    decimal TaxTotal,
    decimal GrandTotal,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FulfilledAt,
    long? SalesInvoiceId,
    IReadOnlyList<CommerceOrderLineDto> Lines,
    string DeliveryMethod,
    string? CouponCode,
    IReadOnlyList<TaxComponentDto>? TaxComponents = null);

public sealed record FulfillCommerceOrderRequest(bool PaymentReceived);
public sealed record UpdateCommerceOrderStatusRequest(string Status, bool PaymentReceived = false);
public sealed record ValidateCommerceCouponRequest(string? Code, decimal Subtotal, string? DeliveryMethod);
public sealed record CommerceCouponValidationDto(
    bool IsValid,
    string? Error,
    string? Code,
    decimal DiscountAmount);

public sealed class CommerceOrderValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("The commerce order request is invalid.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}

public sealed class CommerceStoreSettingsValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("The commerce store settings are invalid.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}

public sealed class CommerceStoreNotFoundException(string message) : Exception(message);

public sealed class CommerceOrderConflictException(string message) : Exception(message);

public sealed class CommerceCustomerAccountValidationException(
    IReadOnlyDictionary<string, string[]> errors)
    : Exception("The customer account request is invalid.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}

public sealed class CommerceCustomerEmailUnavailableException()
    : Exception("Customer account email delivery is unavailable.");

public sealed record CommerceOrderPaymentStartResult(string TransactionId, string GatewayUrl);

public sealed record EcommercePaymentCallbackDetails(
    string TransactionId,
    string Status,
    string StoreSlug,
    string OrderNumber);

public sealed record EcommerceOrderCheckout(
    CheckoutPosSaleRequest Sale,
    SslCommerzCustomerDetails Customer);
