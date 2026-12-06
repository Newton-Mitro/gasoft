using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Finora.Infrastructure.Payments;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure.Tests;

public sealed class StripeGatewayTests
{
    [Fact]
    public void WebhookVerifierRejectsInvalidOrStaleSignatures()
    {
        const string payload = "{\"type\":\"test\"}";
        const string secret = "whsec_test";
        var now = DateTimeOffset.UtcNow;

        Assert.True(StripeWebhookSignatureVerifier.IsValid(
            payload,
            Sign(payload, secret, now),
            secret,
            now));
        Assert.False(StripeWebhookSignatureVerifier.IsValid(
            payload + " ",
            Sign(payload, secret, now),
            secret,
            now));
        Assert.False(StripeWebhookSignatureVerifier.IsValid(
            payload,
            Sign(payload, secret, now.AddMinutes(-6)),
            secret,
            now));
    }

    [Fact]
    public async Task CheckoutSessionUsesBearerAuthAndCurrencyMinorUnits()
    {
        var handler = new CapturingHandler();
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.stripe.com/v1/")
        };
        var client = new StripeCheckoutGatewayClient(
            httpClient,
            Options.Create(new StripeOptions { SecretKey = "sk_test_only" }));

        var session = await client.CreateSessionAsync(
            new StripeCheckoutSessionRequest(
                "TRANSACTION-1",
                "CAD",
                1234,
                "Test product",
                "customer@example.test",
                "https://api.example.test/return",
                "https://api.example.test/cancel"),
            CancellationToken.None);

        Assert.Equal("https://checkout.stripe.test/session", session.Url);
        Assert.Equal("Bearer", handler.Authorization?.Scheme);
        Assert.Equal("sk_test_only", handler.Authorization?.Parameter);
        Assert.Equal("TRANSACTION-1", handler.IdempotencyKey);
        Assert.Contains("unit_amount%5D=1234", handler.FormBody);
        Assert.Contains("currency%5D=cad", handler.FormBody);
        Assert.Contains("customer_email=customer%40example.test", handler.FormBody);
    }

    private static string Sign(string payload, string secret, DateTimeOffset timestamp)
    {
        var unixTimestamp = timestamp.ToUnixTimeSeconds();
        var signedPayload = $"{unixTimestamp}.{payload}";
        var signature = Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes(signedPayload))).ToLowerInvariant();
        return $"t={unixTimestamp},v1={signature}";
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public AuthenticationHeaderValue? Authorization { get; private set; }
        public string? IdempotencyKey { get; private set; }
        public string FormBody { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization;
            IdempotencyKey = request.Headers.GetValues("Idempotency-Key").Single();
            FormBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"id":"cs_test_123","url":"https://checkout.stripe.test/session","status":"open","payment_status":"unpaid","mode":"payment","currency":"cad","amount_total":1234,"metadata":{"transaction_id":"TRANSACTION-1"}}""",
                    Encoding.UTF8,
                    "application/json")
            };
        }
    }
}
