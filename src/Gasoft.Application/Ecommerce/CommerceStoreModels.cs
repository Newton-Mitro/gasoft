using Gasoft.Application.Billing;

namespace Gasoft.Application.Ecommerce;

public sealed record UpdateCommerceStoreSettingsRequest(
    string StoreSlug,
    bool IsEnabled,
    bool CashOnDeliveryEnabled,
    bool SslCommerzEnabled,
    bool StripeEnabled);

public sealed record CommerceStoreSettingsDto(
    long CompanyId,
    string CompanyName,
    string StoreSlug,
    string CurrencyCode,
    bool IsEnabled,
    bool CashOnDeliveryEnabled,
    bool SslCommerzEnabled,
    bool StripeEnabled);

public sealed record PublicStoreDto(
    string StoreSlug,
    string StoreName,
    string CurrencyCode,
    bool CashOnDeliveryEnabled,
    bool SslCommerzEnabled,
    bool StripeEnabled,
    IReadOnlyList<PublicStoreProductDto> Products,
    string? LogoUrl = null);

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
    decimal Popularity = 0);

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
    IReadOnlyList<CreateCommerceOrderLineRequest>? Lines);

public sealed record CreateCommerceOrderLineRequest(long ProductId, decimal Quantity);

public sealed record RegisterStoreCustomerRequest(string? DisplayName, string? Email, string? Password);

public sealed record StoreCustomerLoginRequest(string? Email, string? Password);

public sealed record StoreCustomerEmailTokenRequest(string? Email, string? Token);

public sealed record StoreCustomerEmailRequest(string? Email);

public sealed record StoreCustomerPasswordResetRequest(string? Email, string? Token, string? NewPassword);

public sealed record StoreCustomerSessionDto(string AccessToken, string Email, string DisplayName);

public sealed record StoreCustomerRegistrationResult(string Message, StoreCustomerSessionDto? Session);

public sealed record StoreCustomerOrderDto(
    string OrderNumber,
    string Status,
    string PaymentMethod,
    string PaymentStatus,
    string CurrencyCode,
    decimal GrandTotal,
    DateTimeOffset CreatedAt,
    IReadOnlyList<CommerceOrderLineDto> Lines);

public sealed record CommerceOrderLineDto(
    long ProductId,
    string Sku,
    string Name,
    decimal Quantity,
    decimal UnitPrice,
    decimal Total);

public sealed record PublicCommerceOrderDto(
    string StoreSlug,
    string OrderNumber,
    string Status,
    string PaymentMethod,
    string PaymentStatus,
    string CurrencyCode,
    decimal Subtotal,
    decimal TaxTotal,
    decimal GrandTotal,
    IReadOnlyList<CommerceOrderLineDto> Lines,
    string? GatewayUrl);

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
    decimal GrandTotal,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FulfilledAt,
    long? SalesInvoiceId,
    IReadOnlyList<CommerceOrderLineDto> Lines);

public sealed record FulfillCommerceOrderRequest(bool PaymentReceived);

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
