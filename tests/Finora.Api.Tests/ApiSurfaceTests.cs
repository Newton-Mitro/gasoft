using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Finora.Api.Tests;

public sealed class ApiSurfaceTests : IClassFixture<ApiTestFactory>
{
    private readonly ApiTestFactory _factory;

    public ApiSurfaceTests(ApiTestFactory factory) => _factory = factory;

    public static TheoryData<string> ProtectedRoutes =>
    [
        "/api/v1/account/profile",
        "/api/v1/parties/10",
        "/api/v1/tenant/companies",
        "/api/v1/tenant/users",
        "/api/v1/companies/1/accounts",
        "/api/v1/companies/1/sales-invoices",
        "/api/v1/companies/1/sales-quotes",
        "/api/v1/items",
        "/api/v1/companies/1/reports/trial-balance",
        "/api/v1/companies/1/ai-assistant/status",
        "/api/v1/tenant/backup",
        "/api/v1/companies/1/tax-codes",
        "/api/v1/companies/1/bank-accounts",
        "/api/v1/tenant/consolidation-groups",
        "/api/v1/companies/1/purchase-orders",
        "/api/v1/companies/1/budgets",
        "/api/v1/companies/1/fixed-assets",
        "/api/v1/companies/1/expense-reports",
        "/api/v1/notifications",
        "/api/v1/audit?page=1&pageSize=10",
        "/api/v1/settings/email",
        "/api/v1/companies/1/logo/company.png"
    ];

    [Theory]
    [MemberData(nameof(ProtectedRoutes))]
    public async Task RepresentativeProtectedRoutes_RejectAnonymousRequests(string route)
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(route);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task RepresentativeUploadRoutes_RejectAnonymousRequests()
    {
        using var client = _factory.CreateClient();
        var routes = new[]
        {
            ("/api/v1/account/profile/image", true),
            ("/api/v1/companies/1/logo", true),
            ("/api/v1/companies/1/expense-reports/1/lines/1/receipt", true),
            ("/api/v1/companies/1/inventory/receipts", false)
        };

        foreach (var (route, isFormUpload) in routes)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, route)
            {
                Content = isFormUpload
                    ? new MultipartFormDataContent()
                    : new StringContent("{}", Encoding.UTF8, "application/json")
            };
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task StoreCustomerAccountRequestsAllowNormalProfileActivityBeyondAnonymousLimit()
    {
        using var client = StoreCustomerClient(userId: 987654321);

        for (var request = 0; request < 15; request++)
        {
            using var response = await client.GetAsync(
                "/api/v1/public/stores/sample/account/orders?page=1&pageSize=25");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task RoleProtectedAuditEndpoint_UsesActiveMembershipRole()
    {
        using var anonymous = _factory.CreateClient();
        using var owner = AuthenticatedClient(tenantId: 10, userId: 100, claimedRole: "Member");
        using var admin = AuthenticatedClient(tenantId: 10, userId: 200, claimedRole: "Member");
        using var member = AuthenticatedClient(tenantId: 10, userId: 300, claimedRole: "Owner");

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.GetAsync("/api/v1/audit?page=1&pageSize=10")).StatusCode);

        var ownerResponse = await owner.GetAsync("/api/v1/audit?page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, ownerResponse.StatusCode);
        Assert.Contains("\"items\":[]", await ownerResponse.Content.ReadAsStringAsync());

        var adminResponse = await admin.GetAsync("/api/v1/audit?page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, adminResponse.StatusCode);

        var memberResponse = await member.GetAsync("/api/v1/audit?page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.Forbidden, memberResponse.StatusCode);
    }

    [Fact]
    public async Task EveryProtectedApiRouteRejectsAnonymousRequests()
    {
        using var client = _factory.CreateClient();
        var routes = GetProtectedApiRoutes();

        Assert.NotEmpty(routes);
        foreach (var endpoint in routes)
        {
            using var request = CreateRequest(endpoint);
            using var response = await client.SendAsync(request);
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                response.StatusCode);
        }
    }

    [Fact]
    public async Task EveryRoleRestrictedApiRouteRejectsMemberRequests()
    {
        using var client = AuthenticatedClient(tenantId: 10, userId: 300, claimedRole: "Owner");
        var routes = GetProtectedApiRoutes()
            .Where(endpoint => endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>()
                .SelectMany(policy => policy.Requirements)
                .OfType<RolesAuthorizationRequirement>()
                .Any())
            .ToArray();

        Assert.NotEmpty(routes);
        foreach (var endpoint in routes)
        {
            using var request = CreateRequest(endpoint);
            using var response = await client.SendAsync(request);
            Assert.Equal(
                HttpStatusCode.Forbidden,
                response.StatusCode);
        }
    }

    [Theory]
    [InlineData(10, 999)]
    [InlineData(30, 100)]
    public async Task AuthenticatedRequestWithoutActiveMembership_IsRejected(long tenantId, long userId)
    {
        using var client = AuthenticatedClient(tenantId, userId);

        var response = await client.GetAsync("/api/v1/account/profile");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AuthenticatedRequestWithoutTenantOrUserClaim_IsRejected()
    {
        using var withoutTenant = AuthenticatedClient(tenantId: null, userId: 100);
        using var withoutUser = AuthenticatedClient(tenantId: 10, userId: null);

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await withoutTenant.GetAsync("/api/v1/account/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await withoutUser.GetAsync("/api/v1/account/profile")).StatusCode);
    }

    [Fact]
    public async Task AnonymousReferenceEndpoints_ReturnConfiguredAndEmptyCollections()
    {
        using var client = _factory.CreateClient();

        var currencies = await client.GetAsync("/api/v1/currencies");
        Assert.Equal(HttpStatusCode.OK, currencies.StatusCode);
        Assert.Contains("BDT", await currencies.Content.ReadAsStringAsync());

        var units = await client.GetAsync("/api/v1/units-of-measure");
        Assert.Equal(HttpStatusCode.OK, units.StatusCode);
        Assert.Equal("[]", await units.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AuthenticatedReadRoutes_ReturnTheirEndpointSpecificContracts()
    {
        using var client = AuthenticatedClient(tenantId: 10, userId: 100);

        var profile = await client.GetAsync("/api/v1/account/profile");
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
        Assert.Contains("\"displayName\":\"User 100\"", await profile.Content.ReadAsStringAsync());

        var notificationPage = await client.GetAsync("/api/v1/notifications?page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, notificationPage.StatusCode);
        Assert.Contains("\"items\":[]", await notificationPage.Content.ReadAsStringAsync());

        var emailSettings = await client.GetAsync("/api/v1/settings/email");
        Assert.Equal(HttpStatusCode.OK, emailSettings.StatusCode);
        Assert.Contains("\"smtpPort\":587", await emailSettings.Content.ReadAsStringAsync());

        var missingCompany = await client.GetAsync("/api/v1/companies/999");
        Assert.Equal(HttpStatusCode.NotFound, missingCompany.StatusCode);
    }

    [Fact]
    public async Task InvalidPaginationAndNotificationPreferences_ReturnBadRequestContracts()
    {
        using var client = AuthenticatedClient(tenantId: 10, userId: 100);

        var invalidAudit = await client.GetAsync("/api/v1/audit?page=0&pageSize=101");
        Assert.Equal(HttpStatusCode.BadRequest, invalidAudit.StatusCode);
        Assert.Contains("audit filters or pagination values are invalid",
            await invalidAudit.Content.ReadAsStringAsync());

        var invalidPreferences = await client.PutAsJsonAsync(
            "/api/v1/notifications/preferences",
            new { events = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.BadRequest, invalidPreferences.StatusCode);
        Assert.Contains("one preference for every supported notification event",
            await invalidPreferences.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task InvalidPartyRequest_ReturnsStructuredValidationProblem()
    {
        using var client = AuthenticatedClient(tenantId: 10, userId: 100);

        var response = await client.PostAsJsonAsync("/api/v1/parties", new
        {
            partyNo = "",
            displayName = "Invalid customer",
            isCustomer = false,
            isSupplier = false,
            email = (string?)null,
            phone = (string?)null,
            defaultCurrencyCode = (string?)null
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"party\"", body);
    }

    [Theory]
    [InlineData("POST", "/api/v1/tenant/companies")]
    [InlineData("POST", "/api/v1/tenant/users")]
    [InlineData("POST", "/api/v1/companies/1/account-groups")]
    [InlineData("POST", "/api/v1/companies/1/sales-invoices")]
    [InlineData("POST", "/api/v1/companies/1/sales-quotes")]
    [InlineData("POST", "/api/v1/item-categories")]
    [InlineData("POST", "/api/v1/companies/1/inventory/counts")]
    [InlineData("POST", "/api/v1/companies/1/purchase-orders")]
    [InlineData("POST", "/api/v1/companies/1/budgets")]
    [InlineData("POST", "/api/v1/companies/1/fixed-assets")]
    [InlineData("POST", "/api/v1/companies/1/expense-reports")]
    [InlineData("POST", "/api/v1/companies/1/bank-accounts")]
    [InlineData("POST", "/api/v1/tenant/consolidation-groups")]
    [InlineData("POST", "/api/v1/companies/1/tax-codes")]
    [InlineData("POST", "/api/v1/companies/1/payments")]
    public async Task InvalidRequestShapes_AreRejectedAcrossEndpointGroups(string method, string route)
    {
        using var client = AuthenticatedClient(tenantId: 10, userId: 100);
        using var request = new HttpRequestMessage(new HttpMethod(method), route)
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task InvalidEmailSettings_ReturnFieldValidationProblem()
    {
        using var client = AuthenticatedClient(tenantId: 10, userId: 100);

        var response = await client.PutAsJsonAsync("/api/v1/settings/email", new
        {
            smtpHost = "not a host",
            smtpPort = 70000,
            smtpUsername = "",
            smtpPassword = (string?)null,
            fromEmail = "not-an-email",
            fromName = "Test",
            clearPassword = false
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"smtpHost\"", body);
        Assert.Contains("\"smtpPort\"", body);
        Assert.Contains("\"fromEmail\"", body);
    }

    [Fact]
    public async Task MalformedRegistrationJson_ReturnsBadRequest()
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/tenants/register")
        {
            Content = new StringContent("{", Encoding.UTF8, "application/json")
        };

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private HttpClient AuthenticatedClient(long? tenantId, long? userId, string claimedRole = "Owner")
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateToken(tenantId, userId, claimedRole));
        return client;
    }

    private HttpClient StoreCustomerClient(long userId)
    {
        var client = _factory.CreateClient();
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Email, $"customer{userId}@example.test"),
            new Claim("tenant_id", "10"),
            new Claim("company_id", "20"),
            new Claim("customer_scope", "store")
        };
        var key = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes("test-signing-key-that-is-at-least-32-bytes-long"));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: "Finora.Tests",
            audience: "Finora.Tests.Client:store-customer",
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(30),
            signingCredentials: credentials);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        return client;
    }

    private RouteEndpoint[] GetProtectedApiRoutes() =>
        _factory.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint =>
                endpoint.RoutePattern.RawText?.StartsWith("/api/v1/", StringComparison.Ordinal) == true &&
                endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null &&
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Count > 0)
            .ToArray();

    private static HttpRequestMessage CreateRequest(RouteEndpoint endpoint)
    {
        var route = endpoint.RoutePattern.RawText!;
        var path = Regex.Replace(route, @"\{[^{}]+\}", "1");
        var method = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.FirstOrDefault() ?? "GET";
        return new HttpRequestMessage(new HttpMethod(method), $"{path}?page=1&pageSize=10");
    }

    private static string CreateToken(long? tenantId, long? userId, string role)
    {
        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
        if (userId.HasValue)
            claims.Add(new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString()));
        if (tenantId.HasValue)
            claims.Add(new Claim("tenant_id", tenantId.Value.ToString()));

        var key = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes("test-signing-key-that-is-at-least-32-bytes-long"));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: "Finora.Tests",
            audience: "Finora.Tests.Client",
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(30),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
