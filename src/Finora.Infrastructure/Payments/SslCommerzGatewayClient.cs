using System.Globalization;
using System.Text.Json;
using Finora.Application.Billing;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure.Payments;

public sealed record SslCommerzInitiationRequest(
    string TransactionId,
    decimal Amount,
    string ProductName,
    string CustomerName,
    SslCommerzCustomerDetails Customer,
    string SuccessUrl,
    string FailUrl,
    string CancelUrl);

public sealed record SslCommerzValidationResult(
    string Status,
    string TransactionId,
    string ValueId,
    string Amount,
    string Currency,
    string CurrencyType,
    string CurrencyAmount,
    int? RiskLevel);

public interface ISslCommerzGatewayClient
{
    Task<string> InitiateAsync(
        SslCommerzInitiationRequest request,
        CancellationToken cancellationToken);

    Task<SslCommerzValidationResult> ValidateAsync(
        string valueId,
        CancellationToken cancellationToken);
}

public sealed class SslCommerzGatewayException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public sealed class SslCommerzGatewayUnavailableException(string message)
    : Exception(message);

public sealed class SslCommerzGatewayClient(
    HttpClient httpClient,
    IOptions<SslCommerzOptions> options) : ISslCommerzGatewayClient
{
    private const string SandboxBaseUrl = "https://sandbox.sslcommerz.com/";
    private const string ProductionBaseUrl = "https://securepay.sslcommerz.com/";
    private readonly SslCommerzOptions _options = options.Value;

    public async Task<string> InitiateAsync(
        SslCommerzInitiationRequest request,
        CancellationToken cancellationToken)
    {
        var fields = new Dictionary<string, string>
        {
            ["store_id"] = _options.StoreId,
            ["store_passwd"] = _options.StorePassword,
            ["total_amount"] = FormatAmount(request.Amount),
            ["currency"] = "BDT",
            ["tran_id"] = request.TransactionId,
            ["success_url"] = request.SuccessUrl,
            ["fail_url"] = request.FailUrl,
            ["cancel_url"] = request.CancelUrl,
            ["ipn_url"] = CallbackUrl("ipn"),
            ["shipping_method"] = "NO",
            ["product_name"] = Limit(request.ProductName, 255),
            ["product_category"] = "General",
            ["product_profile"] = "general",
            ["cus_name"] = Limit(request.CustomerName, 50),
            ["cus_email"] = Limit(request.Customer.Email, 50),
            ["cus_add1"] = Limit(request.Customer.AddressLine1, 50),
            ["cus_city"] = Limit(request.Customer.City, 50),
            ["cus_postcode"] = Limit(request.Customer.PostalCode, 30),
            ["cus_country"] = Limit(request.Customer.Country, 50),
            ["cus_phone"] = Limit(request.Customer.Phone, 20),
            ["value_a"] = request.TransactionId
        };
        using var content = new FormUrlEncodedContent(fields);
        using var requestMessage = new HttpRequestMessage(
            HttpMethod.Post,
            Endpoint("gwprocess/v4/api.php"))
        {
            Content = content
        };
        using var response = await SendAsync(
            requestMessage,
            "starting the payment session",
            cancellationToken);
        using var json = await ReadJsonAsync(response, cancellationToken);
        var root = json.RootElement;
        if (!TryReadString(root, "status", out var status) ||
            !string.Equals(status, "SUCCESS", StringComparison.OrdinalIgnoreCase) ||
            !TryReadString(root, "GatewayPageURL", out var gatewayUrl) ||
            !IsGatewayUrlAllowed(gatewayUrl))
        {
            throw new SslCommerzGatewayException("SSLCOMMERZ did not return a valid payment page.");
        }

        return gatewayUrl;
    }

    public async Task<SslCommerzValidationResult> ValidateAsync(
        string valueId,
        CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["val_id"] = valueId,
            ["store_id"] = _options.StoreId,
            ["store_passwd"] = _options.StorePassword,
            ["format"] = "json"
        });
        var query = await content.ReadAsStringAsync(cancellationToken);
        using var requestMessage = new HttpRequestMessage(
            HttpMethod.Get,
            Endpoint($"validator/api/validationserverAPI.php?{query}"));
        using var response = await SendAsync(
            requestMessage,
            "validating the payment",
            cancellationToken);
        using var json = await ReadJsonAsync(response, cancellationToken);
        var root = json.RootElement;
        return new SslCommerzValidationResult(
            ReadString(root, "status"),
            ReadString(root, "tran_id"),
            ReadString(root, "val_id"),
            ReadString(root, "amount"),
            ReadString(root, "currency"),
            ReadString(root, "currency_type"),
            ReadString(root, "currency_amount"),
            int.TryParse(ReadString(root, "risk_level"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var riskLevel)
                ? riskLevel
                : null);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        string operation,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                response.Dispose();
                throw new SslCommerzGatewayException(
                    $"SSLCOMMERZ returned HTTP {statusCode} while {operation}.");
            }

            return response;
        }
        catch (HttpRequestException exception)
        {
            throw new SslCommerzGatewayException($"Could not connect to SSLCOMMERZ while {operation}.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SslCommerzGatewayException($"SSLCOMMERZ timed out while {operation}.", exception);
        }
    }

    private static async Task<JsonDocument> ReadJsonAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            return await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new SslCommerzGatewayException("SSLCOMMERZ returned an unreadable response.", exception);
        }
    }

    private string CallbackUrl(string callbackKind) =>
        $"{_options.CallbackBaseUrl.TrimEnd('/')}/api/v1/payments/sslcommerz/{callbackKind}";

    private Uri Endpoint(string path) =>
        new(new Uri(_options.Sandbox ? SandboxBaseUrl : ProductionBaseUrl), path);

    private bool IsGatewayUrlAllowed(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        string.Equals(
            uri.Host,
            _options.Sandbox ? "sandbox.sslcommerz.com" : "securepay.sslcommerz.com",
            StringComparison.OrdinalIgnoreCase);

    private static bool TryReadString(JsonElement element, string propertyName, out string value)
    {
        value = ReadString(element, propertyName);
        return value.Length > 0;
    }

    private static string ReadString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value))
            return "";
        return value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : value.ToString();
    }

    private static string FormatAmount(decimal value) =>
        value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Limit(string value, int length) =>
        value.Length <= length ? value : value[..length];
}
