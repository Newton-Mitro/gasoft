using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using Finora.Domain.Entities;
using Finora.Domain.Notifications;
using Finora.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Finora.Api.Tests;

public sealed class ApiEndpointTests : IClassFixture<ApiTestFactory>
{
    private readonly ApiTestFactory _factory;

    public ApiEndpointTests(ApiTestFactory factory) => _factory = factory;

    [Fact]
    public async Task HealthAndPublicConfig_AreAnonymousAndReturnConfiguredPayloads()
    {
        var client = _factory.CreateClient();

        var health = await client.GetAsync("/health");
        Assert.True(
            health.StatusCode == HttpStatusCode.OK,
            await health.Content.ReadAsStringAsync());
        Assert.Contains("\"status\":\"healthy\"", await health.Content.ReadAsStringAsync());

        var config = await client.GetAsync("/api/v1/public/app-config");
        Assert.Equal(HttpStatusCode.OK, config.StatusCode);
        var json = await config.Content.ReadAsStringAsync();
        Assert.Contains("\"appName\":\"Test Finora\"", json);
        Assert.Contains("\"mainAppUrl\":\"https://main.example.test\"", json);
        Assert.Contains("\"posAppUrl\":\"https://pos.example.test\"", json);
        Assert.Contains("\"commerceAppUrl\":\"https://storefront.example.test\"", json);
    }

    [Theory]
    [InlineData("/api/v1/public/stores/not-published")]
    [InlineData("/api/v1/public/stores/not-published/logo")]
    [InlineData("/api/v1/public/stores/not-published/orders/EC-0123456789ABCDEF")]
    public async Task PublicStorefrontAndOrderTracking_AreAnonymousAndDoNotExposeUnknownStores(string route)
    {
        var response = await _factory.CreateClient().GetAsync(route);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task StoreCustomerRegistration_IsAvailableWithoutWorkspaceAuthentication()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync(
            "/api/v1/public/stores/sample/account/register",
            new
            {
                displayName = "Store Customer",
                email = "customer@example.test",
                password = "StrongPassword1!"
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Check your email", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task StoreCustomerOrders_RequireCustomerAudienceAndCannotAccessWorkspaceEndpoints()
    {
        var client = _factory.CreateClient();
        var anonymousResponse = await client.GetAsync("/api/v1/public/stores/sample/account/orders");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

        client.DefaultRequestHeaders.Authorization =
            new("Bearer", CreateToken(10, 100, "Owner"));
        var workspaceTokenResponse = await client.GetAsync("/api/v1/public/stores/sample/account/orders");
        Assert.Equal(HttpStatusCode.Unauthorized, workspaceTokenResponse.StatusCode);

        client.DefaultRequestHeaders.Authorization =
            new("Bearer", CreateStoreCustomerToken(100, 10, 20));
        var customerResponse = await client.GetAsync("/api/v1/public/stores/sample/account/orders");
        Assert.Equal(HttpStatusCode.OK, customerResponse.StatusCode);

        var workspaceProfileResponse = await client.GetAsync("/api/v1/account/profile");
        Assert.Equal(HttpStatusCode.Unauthorized, workspaceProfileResponse.StatusCode);
    }

    [Fact]
    public async Task Login_InvalidCredentials_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/token", new
        {
            email = "owner@example.test",
            password = "wrong-password",
            tenantId = 10
        });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_ValidCredentials_ReturnsWorkspaceTokenContract()
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/token", new
        {
            email = "owner@example.test",
            password = "ValidPassword1!",
            tenantId = 10
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"accessToken\":\"test-token\"", json);
        Assert.Contains("\"tenantId\":10", json);
        Assert.Contains("\"companyId\":1", json);
        Assert.Contains("\"workspaceSlug\":\"acme\"", json);
    }

    [Fact]
    public async Task CreatePurchaseBill_AllowsBlankBillNumber()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", CreateToken(10, 100, "Owner"));

        var response = await client.PostAsJsonAsync(
            "/api/v1/companies/1/purchase-bills",
            new
            {
                partyId = 0,
                billNumber = "",
                billDate = new DateOnly(2026, 6, 15),
                dueDate = new DateOnly(2026, 7, 15),
                currencyCode = "USD",
                exchangeRate = 1m,
                lines = new[]
                {
                    new
                    {
                        accountId = 1,
                        taxCodeId = (long?)null,
                        description = "Office supplies",
                        quantity = 1m,
                        unitPrice = 15m,
                        taxCodeIds = Array.Empty<long>()
                    }
                }
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var errors = document.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty("partyId", out _));
        Assert.False(errors.TryGetProperty("billNumber", out _));
    }

    [Fact]
    public async Task Login_MissingAndInvalidFields_ReturnValidationProblemContract()
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/token", new
        {
            email = "",
            password = "",
            tenantId = 0
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"email\"", json);
        Assert.Contains("\"password\"", json);
        Assert.Contains("\"tenantId\"", json);
    }

    [Fact]
    public async Task MalformedJsonId_IsRejectedAsBadRequest()
    {
        var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/token")
        {
            Content = new StringContent(
                """{"email":"owner@example.test","password":"ValidPassword1!","tenantId":"not-a-number"}""",
                Encoding.UTF8,
                "application/json")
        };

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedEndpoint_RequiresAuthentication()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/v1/account/profile");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task TenantLicenseSummary_AllowsActiveWorkspaceMembers()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Tenants.Add(new Tenant { Id = 10, Name = "Workspace", Slug = "acme" });
            db.LicensePlans.AddRange(
                new LicensePlan
                {
                    Code = "STARTER",
                    Name = "Starter",
                    MaxCompanies = 3,
                    MaxActiveMembers = 5,
                    BillingTerm = "MonthlyOrAnnual",
                    IsAvailable = true
                },
                new LicensePlan
                {
                    Code = "FREE",
                    Name = "Free",
                    MaxCompanies = 1,
                    MaxActiveMembers = 2,
                    BillingTerm = "Perpetual",
                    IsAvailable = true
                });
            db.TenantLicenses.Add(new TenantLicense
            {
                TenantId = 10,
                PlanCode = "STARTER",
                Status = "Active",
                StartsAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow,
                Version = 1
            });
            await db.SaveChangesAsync();
        }

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", CreateToken(10, 300, "Member"));

        var response = await client.GetAsync("/api/v1/tenant/license");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"planCode\":\"STARTER\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task TenantLicensePlans_ReturnsEveryAvailablePlanToWorkspaceAdmins()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            foreach (var (code, name, billingTerm) in new[]
            {
                ("BUSINESS", "Business", "MonthlyOrAnnual"),
                ("ENTERPRISE", "Enterprise", "Contract"),
                ("FREE", "Free", "Perpetual"),
                ("LEGACY", "Legacy", "Perpetual"),
                ("STARTER", "Starter", "MonthlyOrAnnual"),
                ("TRIAL", "Trial", "Trial")
            })
            {
                if (!db.LicensePlans.Any(plan => plan.Code == code))
                {
                    db.LicensePlans.Add(new LicensePlan
                    {
                        Code = code,
                        Name = name,
                        BillingTerm = billingTerm,
                        IsAvailable = true
                    });
                }
            }

            if (!db.LicensePlans.Any(plan => plan.Code == "HIDDEN"))
            {
                db.LicensePlans.Add(new LicensePlan
                {
                    Code = "HIDDEN",
                    Name = "Hidden",
                    BillingTerm = "Perpetual",
                    IsAvailable = false
                });
            }

            await db.SaveChangesAsync();
        }

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", CreateToken(10, 100, "Owner"));

        var response = await client.GetAsync("/api/v1/tenant/license/plans");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        foreach (var code in new[] { "BUSINESS", "ENTERPRISE", "FREE", "LEGACY", "STARTER", "TRIAL" })
            Assert.Contains($"\"code\":\"{code}\"", json);
        Assert.DoesNotContain("\"code\":\"HIDDEN\"", json);
    }

    [Fact]
    public async Task TenantLicenseSummary_RequiresActiveWorkspaceMembership()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", CreateToken(10, 400, "Member"));

        var response = await client.GetAsync("/api/v1/tenant/license");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithActiveMembership_ReturnsUserProfile()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", CreateToken(10, 100, "Owner"));

        var response = await client.GetAsync("/api/v1/account/profile");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"displayName\":\"User 100\"", json);
        Assert.Contains("\"email\":\"user100@example.test\"", json);
    }

    [Fact]
    public async Task NotificationInbox_ResolvesBusinessCategoryAndModuleLink()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", CreateToken(10, 100, "Owner"));
        var notificationTitle = $"Invoice posted {Guid.NewGuid():N}";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Notifications.Add(new AppNotification
            {
                TenantId = 10,
                UserId = 100,
                Title = notificationTitle,
                Message = "An invoice was posted.",
                Category = "workflow",
                EventType = NotificationEvents.SalesInvoicePosted,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var response = await client.GetAsync("/api/v1/notifications?page=1&pageSize=20");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains(notificationTitle, json);
        Assert.Contains("\"category\":\"Sales\"", json);
        Assert.Contains("\"link\":\"/sales-invoices\"", json);
    }

    [Fact]
    public async Task NotificationPreferences_IncludeSuccessfulSignInAlert()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", CreateToken(10, 100, "Owner"));

        var response = await client.GetAsync("/api/v1/notifications/preferences");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"eventType\":\"sign-in-succeeded\"", json);
        Assert.Contains("\"name\":\"Successful sign-in\"", json);
        Assert.Contains("\"category\":\"Security\"", json);
        Assert.Contains("\"inAppEnabled\":true", json);
        Assert.Contains("\"emailEnabled\":false", json);
    }

    [Fact]
    public async Task AuditActionFiltersIncludeWorkspaceAdministrationEvents()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", CreateToken(10, 100, "Owner"));

        var response = await client.GetAsync("/api/v1/audit?page=1&pageSize=25");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"action\":\"CompanyDeleted\"", json);
        Assert.Contains("\"action\":\"WorkspaceBackupExported\"", json);
        Assert.Contains("\"action\":\"WorkspaceRestored\"", json);
    }

    [Fact]
    public async Task AuthenticatedUserWithoutTenantClaims_IsRejectedByMembershipMiddleware()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", CreateToken(null, 100, "Owner"));

        var response = await client.GetAsync("/api/v1/account/profile");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(10, 100, "\"partyNo\":\"P-10\"", "\"displayName\":\"Tenant 10 party\"")]
    [InlineData(20, 200, "\"partyNo\":\"P-20\"", "\"displayName\":\"Tenant 20 party\"")]
    public async Task PartyLookup_UsesAuthenticatedTenantClaim(
        long tenantId, long userId, string partyNo, string displayName)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", CreateToken(tenantId, userId, "Owner"));

        var response = await client.GetAsync($"/api/v1/parties/{tenantId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains(partyNo, json);
        Assert.Contains(displayName, json);
    }

    [Fact]
    public async Task TenantCanOnlyReadItsOwnPartyId()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", CreateToken(10, 100, "Owner"));

        var response = await client.GetAsync("/api/v1/parties/20");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("this tenant", await response.Content.ReadAsStringAsync());
    }

    private static string CreateToken(long? tenantId, long userId, string role)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Role, role)
        };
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

    private static string CreateStoreCustomerToken(long userId, long tenantId, long companyId)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Email, "customer@example.test"),
            new Claim("tenant_id", tenantId.ToString()),
            new Claim("company_id", companyId.ToString()),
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
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
