using System.Net;
using System.Text;
using Gasoft.Application.Billing;
using Gasoft.Infrastructure.Payments;
using Microsoft.Extensions.Options;

namespace Gasoft.Infrastructure.Tests;

public sealed class SslCommerzGatewayClientTests
{
    [Fact]
    public async Task InitiationUsesSandboxPostAndReturnsOnlyGatewayHostedUrl()
    {
        var handler = new GatewayResponseHandler(
            """{"status":"SUCCESS","GatewayPageURL":"https://sandbox.sslcommerz.com/gwprocess/v4/gw.php?Q=test"}""");
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient, sandbox: true);

        var url = await client.InitiateAsync(CreateInitiationRequest(), CancellationToken.None);

        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("https://sandbox.sslcommerz.com/gwprocess/v4/api.php", handler.RequestUri?.AbsoluteUri);
        Assert.Contains("total_amount=10.00", handler.Body);
        Assert.Contains("store_passwd=sandbox-secret", handler.Body);
        Assert.Equal("https://sandbox.sslcommerz.com/gwprocess/v4/gw.php?Q=test", url);
    }

    [Fact]
    public async Task ValidationUsesGetAndParsesOriginalCurrencyAmount()
    {
        var handler = new GatewayResponseHandler(
            """{"status":"VALID","tran_id":"TX-1","val_id":"VAL-1","amount":"10.00","currency":"BDT","currency_type":"BDT","currency_amount":"10.00","risk_level":"0"}""");
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient, sandbox: true);

        var result = await client.ValidateAsync("VAL-1", CancellationToken.None);

        Assert.Equal(HttpMethod.Get, handler.Method);
        Assert.Equal(
            "https://sandbox.sslcommerz.com/validator/api/validationserverAPI.php",
            handler.RequestUri?.GetLeftPart(UriPartial.Path));
        Assert.Contains("val_id=VAL-1", handler.RequestUri?.Query);
        Assert.Contains("store_passwd=sandbox-secret", handler.RequestUri?.Query);
        Assert.Equal("BDT", result.CurrencyType);
        Assert.Equal("10.00", result.CurrencyAmount);
        Assert.Equal(0, result.RiskLevel);
    }

    [Fact]
    public async Task InitiationRejectsPaymentUrlOutsideTheConfiguredGateway()
    {
        var handler = new GatewayResponseHandler(
            """{"status":"SUCCESS","GatewayPageURL":"https://attacker.example/collect"}""");
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient, sandbox: true);

        await Assert.ThrowsAsync<SslCommerzGatewayException>(() =>
            client.InitiateAsync(CreateInitiationRequest(), CancellationToken.None));
    }

    private static SslCommerzGatewayClient CreateClient(HttpClient client, bool sandbox) =>
        new(client, Options.Create(new SslCommerzOptions
        {
            StoreId = "sandbox-store",
            StorePassword = "sandbox-secret",
            Sandbox = sandbox,
            CallbackBaseUrl = "https://api.example.test"
        }));

    private static SslCommerzInitiationRequest CreateInitiationRequest() =>
        new(
            "TX-1",
            10,
            "POS sale",
            "Test Customer",
            new SslCommerzCustomerDetails(
                "customer@example.test",
                "01712345678",
                "1 Main Street",
                "Dhaka",
                "1000",
                "Bangladesh"),
            "https://api.example.test/success",
            "https://api.example.test/fail",
            "https://api.example.test/cancel");

    private sealed class GatewayResponseHandler(string responseBody) : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? RequestUri { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Method = request.Method;
            RequestUri = request.RequestUri;
            Body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
            };
        }
    }
}
