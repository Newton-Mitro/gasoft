using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure.Payments;

public sealed record StripeCheckoutSession(
    string Id,
    string? Url,
    string? Status,
    string? PaymentStatus,
    string? Mode,
    string? Currency,
    long? AmountTotal,
    IReadOnlyDictionary<string, string> Metadata);

public sealed record StripeCheckoutSessionRequest(
    string TransactionId,
    string CurrencyCode,
    long AmountMinor,
    string Description,
    string? CustomerEmail,
    string SuccessUrl,
    string CancelUrl);

public interface IStripeCheckoutGatewayClient
{
    Task<StripeCheckoutSession> CreateSessionAsync(
        StripeCheckoutSessionRequest request,
        CancellationToken cancellationToken);

    Task<StripeCheckoutSession> GetSessionAsync(
        string sessionId,
        CancellationToken cancellationToken);

    Task<StripeCheckoutSession> ExpireSessionAsync(
        string sessionId,
        CancellationToken cancellationToken);
}

public sealed class StripeCheckoutGatewayClient(
    HttpClient httpClient,
    IOptions<StripeOptions> options) : IStripeCheckoutGatewayClient
{
    private readonly StripeOptions _options = options.Value;

    public async Task<StripeCheckoutSession> CreateSessionAsync(
        StripeCheckoutSessionRequest request,
        CancellationToken cancellationToken)
    {
        var fields = new Dictionary<string, string>
        {
            ["mode"] = "payment",
            ["success_url"] = request.SuccessUrl,
            ["cancel_url"] = request.CancelUrl,
            ["client_reference_id"] = request.TransactionId,
            ["billing_address_collection"] = "required",
            ["line_items[0][price_data][currency]"] = request.CurrencyCode.ToLowerInvariant(),
            ["line_items[0][price_data][unit_amount]"] = request.AmountMinor.ToString(CultureInfo.InvariantCulture),
            ["line_items[0][price_data][product_data][name]"] = request.Description,
            ["line_items[0][quantity]"] = "1",
            ["metadata[transaction_id]"] = request.TransactionId,
            ["payment_intent_data[metadata][transaction_id]"] = request.TransactionId
        };
        if (!string.IsNullOrWhiteSpace(request.CustomerEmail))
            fields["customer_email"] = request.CustomerEmail;

        using var content = new FormUrlEncodedContent(fields);
        return await SendAsync(HttpMethod.Post, "checkout/sessions", content, request.TransactionId, cancellationToken);
    }

    public Task<StripeCheckoutSession> GetSessionAsync(
        string sessionId,
        CancellationToken cancellationToken) =>
        SendAsync(
            HttpMethod.Get,
            $"checkout/sessions/{Uri.EscapeDataString(sessionId)}",
            null,
            null,
            cancellationToken);

    public Task<StripeCheckoutSession> ExpireSessionAsync(
        string sessionId,
        CancellationToken cancellationToken) =>
        SendAsync(
            HttpMethod.Post,
            $"checkout/sessions/{Uri.EscapeDataString(sessionId)}/expire",
            new FormUrlEncodedContent(new Dictionary<string, string>()),
            null,
            cancellationToken);

    private async Task<StripeCheckoutSession> SendAsync(
        HttpMethod method,
        string path,
        HttpContent? content,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.SecretKey))
            throw new StripeGatewayUnavailableException("Stripe is not configured on this server.");

        using var request = new HttpRequestMessage(method, path)
        {
            Content = content
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.SecretKey);
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
            request.Headers.Add("Idempotency-Key", idempotencyKey);

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new StripeGatewayUnavailableException("Stripe is temporarily unavailable.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new StripeGatewayUnavailableException("Stripe did not respond in time.", exception);
        }

        using (response)
        {
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new StripeGatewayException(GetStripeError(responseBody));

            try
            {
                using var document = JsonDocument.Parse(responseBody);
                return ParseSession(document.RootElement);
            }
            catch (JsonException exception)
            {
                throw new StripeGatewayException("Stripe returned an invalid checkout response.", exception);
            }
        }
    }

    internal static StripeCheckoutSession ParseSession(JsonElement value)
    {
        var id = ReadString(value, "id");
        if (string.IsNullOrWhiteSpace(id))
            throw new StripeGatewayException("Stripe returned a checkout session without an ID.");

        return new StripeCheckoutSession(
            id,
            ReadString(value, "url"),
            ReadString(value, "status"),
            ReadString(value, "payment_status"),
            ReadString(value, "mode"),
            ReadString(value, "currency"),
            value.TryGetProperty("amount_total", out var amount) && amount.TryGetInt64(out var amountTotal)
                ? amountTotal
                : null,
            ReadMetadata(value));
    }

    private static IReadOnlyDictionary<string, string> ReadMetadata(JsonElement value)
    {
        if (!value.TryGetProperty("metadata", out var metadata) || metadata.ValueKind != JsonValueKind.Object)
            return new Dictionary<string, string>();

        return metadata.EnumerateObject()
            .Where(item => item.Value.ValueKind == JsonValueKind.String)
            .ToDictionary(item => item.Name, item => item.Value.GetString() ?? "", StringComparer.Ordinal);
    }

    private static string? ReadString(JsonElement value, string propertyName) =>
        value.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static string GetStripeError(string responseBody)
    {
        try
        {
            using var document = JsonDocument.Parse(responseBody);
            if (document.RootElement.TryGetProperty("error", out var error) &&
                error.TryGetProperty("message", out var message) &&
                message.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(message.GetString()))
                return $"Stripe could not process the request: {message.GetString()}";
        }
        catch (JsonException)
        {
        }

        return "Stripe could not process the request.";
    }
}

public class StripeGatewayException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public sealed class StripeGatewayUnavailableException(string message, Exception? innerException = null)
    : StripeGatewayException(message, innerException);

public sealed class StripePaymentValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("The Stripe payment request is invalid.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}

public sealed class StripeWebhookSignatureException()
    : Exception("The Stripe webhook signature is invalid.");
