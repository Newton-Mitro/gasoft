using Finora.Application.Abstractions;
using Finora.Application.Authentication;
using Finora.Application.Common;
using Finora.Application.Ecommerce;
using Finora.Application.Parties;
using Finora.Application.TenantUsers;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Finora.Infrastructure.Authentication;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Finora.Api.Tests;

public sealed class ApiTestFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = $"finora-api-{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:Issuer", "Finora.Tests");
        builder.UseSetting("Jwt:Audience", "Finora.Tests.Client");
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-that-is-at-least-32-bytes-long");
        builder.UseSetting("Jwt:ExpiresInMinutes", "60");
        builder.UseSetting("ConnectionStrings:Default", "Host=localhost;Database=finora-tests");
        builder.UseSetting("App:Name", "Test Finora");
        builder.UseSetting("App:MainUrl", "https://main.example.test/path");
        builder.UseSetting("App:PosUrl", "https://pos.example.test/path");
        builder.UseSetting("App:CommerceUrl", "https://storefront.example.test/path");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = "Finora.Tests",
                ["Jwt:Audience"] = "Finora.Tests.Client",
                ["Jwt:SigningKey"] = "test-signing-key-that-is-at-least-32-bytes-long",
                ["Jwt:ExpiresInMinutes"] = "60",
                ["ConnectionStrings:Default"] = "Host=localhost;Database=finora-tests",
                ["App:Name"] = "Test Finora",
                ["App:MainUrl"] = "https://main.example.test/path",
                ["App:PosUrl"] = "https://pos.example.test/path",
                ["App:CommerceUrl"] = "https://storefront.example.test/path"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IHostedService>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.RemoveAll<ICurrentTenant>();
            services.RemoveAll<IAuthService>();
            services.RemoveAll<IAccountService>();
            services.RemoveAll<IPartyService>();
            services.RemoveAll<ICompanyReadService>();
            services.RemoveAll<ITenantUserService>();
            services.RemoveAll<ICommerceCustomerAccountService>();

            services.AddScoped<ICurrentTenant, CurrentTenant>();
            services.AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));
            services.AddSingleton<IAuthService, FakeAuthService>();
            services.AddSingleton<IAccountService, FakeAccountService>();
            services.AddSingleton<IPartyService, FakePartyService>();
            services.AddSingleton<ICompanyReadService, FakeCompanyReadService>();
            services.AddSingleton<ITenantUserService, FakeTenantUserService>();
            services.AddSingleton<ICommerceCustomerAccountService, FakeCommerceCustomerAccountService>();
        });
    }
}

public sealed class FakeCommerceCustomerAccountService : ICommerceCustomerAccountService
{
    public Task<StoreCustomerRegistrationResult> RegisterAsync(
        string storeSlug,
        RegisterStoreCustomerRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(new StoreCustomerRegistrationResult("Check your email.", null));

    public Task<StoreCustomerSessionDto?> LoginAsync(
        string storeSlug,
        StoreCustomerLoginRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult<StoreCustomerSessionDto?>(null);

    public Task<StoreCustomerSessionDto?> ConfirmEmailAsync(
        string storeSlug,
        StoreCustomerEmailTokenRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult<StoreCustomerSessionDto?>(null);

    public Task<StoreCustomerSessionDto?> UpdateProfileAsync(
        string storeSlug,
        long userId,
        long tenantId,
        long companyId,
        UpdateStoreCustomerProfileRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult<StoreCustomerSessionDto?>(null);

    public Task<bool> RequestPasswordResetAsync(
        string storeSlug,
        string? email,
        CancellationToken cancellationToken) =>
        Task.FromResult(true);

    public Task<IReadOnlyDictionary<string, string[]>?> ResetPasswordAsync(
        string storeSlug,
        StoreCustomerPasswordResetRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, string[]>?>(null);

    public Task<bool> CanAccessStoreAsync(
        string storeSlug,
        long userId,
        long tenantId,
        long companyId,
        CancellationToken cancellationToken) =>
        Task.FromResult(true);

    public Task<PagedResultDto<StoreCustomerOrderDto>?> GetOrdersPageAsync(
        string storeSlug,
        long userId,
        long tenantId,
        long companyId,
        int page,
        int pageSize,
        CancellationToken cancellationToken) =>
        Task.FromResult<PagedResultDto<StoreCustomerOrderDto>?>(new([], page, pageSize, 0, 0));
}

public sealed class FakeTenantUserService : ITenantUserService
{
    public Task<string?> GetActiveMembershipRoleAsync(
        long tenantId, long userId, CancellationToken cancellationToken)
        => Task.FromResult<string?>(
            tenantId is not (10 or 20)
                ? null
                : userId switch
                {
                    100 => "Owner",
                    200 => "Admin",
                    300 => "Member",
                    _ => null
                });

    public Task<TenantManagerDto?> GetManagerAsync(long tenantId, long userId, CancellationToken cancellationToken)
    {
        var role = tenantId is 10 or 20
            ? userId switch
            {
                100 => "Owner",
                200 => "Admin",
                _ => null
            }
            : null;
        return Task.FromResult<TenantManagerDto?>(
            role is null ? null : new TenantManagerDto(tenantId, role));
    }
    public Task<IReadOnlyList<TenantUserDto>> GetUsersAsync(long tenantId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TenantUserDto>>([]);
    public Task<PagedResultDto<TenantUserDto>> GetUsersPageAsync(
        long tenantId, int page, int pageSize, CancellationToken cancellationToken) =>
        Task.FromResult(new PagedResultDto<TenantUserDto>([], page, pageSize, 0, 0));
    public Task<TenantUserDto?> GetUserAsync(long tenantId, long userId, CancellationToken cancellationToken) =>
        Task.FromResult<TenantUserDto?>(null);
    public Task<TenantUserDto> CreateAsync(TenantManagerDto manager, CreateTenantUserRequest request, CancellationToken cancellationToken) =>
        Task.FromException<TenantUserDto>(new TenantUserValidationException(
            new Dictionary<string, string[]>
            {
                ["email"] = ["Enter a valid email address (maximum 256 characters)."]
            }));
    public Task<TenantUserDto> AddExistingAsync(TenantManagerDto manager, AddExistingTenantUserRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
    public Task<TenantUserDto?> UpdateAsync(TenantManagerDto manager, long userId, UpdateTenantUserRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

public sealed class FakeAuthService : IAuthService
{
    public Task<IReadOnlyList<AvailableWorkspace>?> GetAvailableWorkspacesAsync(
        string email, string password, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<AvailableWorkspace>?>(
            email == "owner@example.test" && password == "ValidPassword1!"
                ? [new AvailableWorkspace(10, "Acme")]
                : null);

    public Task<AuthenticatedWorkspace?> AuthenticateAsync(
        string email, string password, long tenantId, CancellationToken cancellationToken)
        => Task.FromResult<AuthenticatedWorkspace?>(
            email == "owner@example.test" && password == "ValidPassword1!" && tenantId == 10
                ? new AuthenticatedWorkspace("test-token", 10, 1, "acme")
                : null);

    public Task<bool> RequestPasswordResetAsync(string? email, CancellationToken cancellationToken) =>
        Task.FromResult(true);

    public Task<IReadOnlyDictionary<string, string[]>?> ResetPasswordAsync(
        string? email, string? token, string? newPassword, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, string[]>?>(null);
}

public sealed class FakeAccountService : IAccountService
{
    public Task<AccountProfileDto?> GetProfileAsync(long userId, CancellationToken cancellationToken) =>
        Task.FromResult<AccountProfileDto?>(
            userId is 100 or 200
                ? new AccountProfileDto($"User {userId}", $"user{userId}@example.test", null)
                : null);

    public Task<AccountProfileDto?> UpdateProfileAsync(long userId, string? displayName, CancellationToken cancellationToken) =>
        Task.FromResult<AccountProfileDto?>(new AccountProfileDto(displayName ?? "User", "user@example.test", null));
    public Task<AccountProfileDto?> UpdateProfileImageAsync(long userId, string? profileImageUrl, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
    public Task<IReadOnlyDictionary<string, string[]>?> ChangePasswordAsync(
        long userId, string? currentPassword, string? newPassword) =>
        throw new NotSupportedException();
}

public sealed class FakePartyService(IHttpContextAccessor httpContextAccessor) : IPartyService
{
    public Task<IReadOnlyList<PartyDto>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PartyDto>>([]);
    public Task<PartyDto> GetOrCreateWalkInCustomerAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException();
    public Task<PagedResultDto<PartyDto>> GetPageAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken,
        bool? isCustomer = null,
        bool? isSupplier = null,
        string? search = null,
        long? companyId = null) =>
        Task.FromResult(new PagedResultDto<PartyDto>([], page, pageSize, 0, 0));

    public Task<PartyDto?> GetAsync(long partyId, CancellationToken cancellationToken)
    {
        var tenantValue = httpContextAccessor.HttpContext?.User.FindFirstValue("tenant_id");
        if (!long.TryParse(tenantValue, out var tenantId) || partyId != tenantId)
            return Task.FromResult<PartyDto?>(null);
        return Task.FromResult<PartyDto?>(
            new PartyDto(partyId, $"P-{tenantId}", $"Tenant {tenantId} party", true, false, null, null, "BDT"));
    }

    public Task<PartyDto> CreateAsync(CreatePartyRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
    public Task<PartyDto?> UpdateAsync(long partyId, UpdatePartyRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
    public Task<IReadOnlyList<PartyAddressDto>?> GetAddressesAsync(long partyId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PartyAddressDto>?>([]);
    public Task<PagedResultDto<PartyAddressDto>?> GetAddressesPageAsync(
        long partyId, int page, int pageSize, CancellationToken cancellationToken) =>
        Task.FromResult<PagedResultDto<PartyAddressDto>?>(
            new PagedResultDto<PartyAddressDto>([], page, pageSize, 0, 0));
    public Task<PartyAddressDto?> GetAddressAsync(long partyId, long addressId, CancellationToken cancellationToken) =>
        Task.FromResult<PartyAddressDto?>(null);
    public Task<PartyAddressDto?> CreateAddressAsync(
        long partyId, CreatePartyAddressRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
    public Task<PartyAddressDto?> UpdateAddressAsync(
        long partyId, long addressId, CreatePartyAddressRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

public sealed class FakeCompanyReadService : ICompanyReadService
{
    public Task<IReadOnlyList<CurrencyDto>> GetCurrenciesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CurrencyDto>>([new CurrencyDto("BDT", "Bangladeshi Taka", 2)]);
    public Task<Finora.Application.Companies.CompanyDto?> GetCompanyAsync(
        long companyId, CancellationToken cancellationToken) =>
        Task.FromResult<Finora.Application.Companies.CompanyDto?>(null);
}
