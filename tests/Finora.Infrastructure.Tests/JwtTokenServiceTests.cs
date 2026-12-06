using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Finora.Infrastructure.Authentication;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure.Tests;

public sealed class JwtTokenServiceTests
{
    [Fact]
    public void StoreCustomerTokenUsesIsolatedAudienceAndCompanyScope()
    {
        var service = new JwtTokenService(Options.Create(new JwtOptions
        {
            Issuer = "Finora.Tests",
            Audience = "Finora.Tests.Client",
            SigningKey = "test-signing-key-that-is-at-least-32-bytes-long",
            ExpiresInMinutes = 600
        }));

        var token = new JwtSecurityTokenHandler().ReadJwtToken(
            service.CreateStoreCustomerToken(100, "customer@example.test", 10, 20));

        Assert.Equal("Finora.Tests.Client:store-customer", Assert.Single(token.Audiences));
        Assert.Equal("20", token.Claims.Single(claim => claim.Type == "company_id").Value);
        Assert.Equal("store", token.Claims.Single(claim => claim.Type == "customer_scope").Value);
        Assert.DoesNotContain(token.Claims, claim => claim.Type == ClaimTypes.Role);
        var lifetime = token.ValidTo - DateTime.UtcNow;
        Assert.InRange(lifetime.TotalMinutes, 59, 60);
    }
}
