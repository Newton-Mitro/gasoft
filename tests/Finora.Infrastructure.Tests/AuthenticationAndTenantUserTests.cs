using Finora.Application.Authentication;
using Finora.Application.Abstractions;
using Finora.Application.TenantUsers;
using Finora.Domain.Entities;
using Finora.Domain.Notifications;
using Finora.Infrastructure.Authentication;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Finora.Infrastructure.Tests;

public sealed class AuthenticationAndTenantUserTests
{
    [Fact]
    public async Task AuthenticateReturnsOnlyActiveTenantMembershipWithACompany()
    {
        await using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await CreateUserAsync(users, "member@example.test");
        db.Tenants.AddRange(
            new Tenant { Id = 12, Name = "Active workspace", Slug = "active-workspace" },
            new Tenant { Id = 13, Name = "Inactive workspace", Slug = "inactive-workspace", Status = "inactive" });
        db.Companies.Add(new Company
        {
            Id = 56,
            TenantId = 12,
            Code = "ACTIVE",
            LegalName = "Active Company",
            FunctionalCurrencyCode = "USD"
        });
        db.TenantUsers.AddRange(
            new TenantUser { TenantId = 12, UserId = user.Id, Role = "Member", IsActive = true },
            new TenantUser { TenantId = 13, UserId = user.Id, Role = "Admin", IsActive = true });
        await db.SaveChangesAsync();

        var service = new AuthService(
            scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>(),
            db,
            new TokenServiceStub(),
            users,
            new EmailSenderStub(),
            Options.Create(new EmailOptions { FrontendBaseUrl = "https://example.test" }),
            scope.ServiceProvider.GetRequiredService<ILogger<AuthService>>());

        var workspaces = await service.GetAvailableWorkspacesAsync(
            "member@example.test", "OldPassword1!", CancellationToken.None);
        Assert.Equal(12, Assert.Single(workspaces!).TenantId);

        var authenticated = await service.AuthenticateAsync(
            "member@example.test", "OldPassword1!", 12, CancellationToken.None);
        Assert.NotNull(authenticated);
        Assert.Equal(56, authenticated.CompanyId);
        Assert.Equal("active-workspace", authenticated.WorkspaceSlug);
        var signInNotification = await db.Notifications.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(user.Id, signInNotification.UserId);
        Assert.Equal(NotificationEvents.SignInSucceeded, signInNotification.EventType);
        Assert.Equal("Successful sign-in", signInNotification.Title);
        Assert.Null(await service.AuthenticateAsync(
            "member@example.test", "WrongPassword1!", 12, CancellationToken.None));
    }

    [Fact]
    public async Task TenantUserCreateAddAndUpdateEnforceMembershipRules()
    {
        await using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        db.Tenants.Add(new Tenant { Id = 12, Name = "Workspace", Slug = "workspace" });
        await db.SaveChangesAsync();
        await TenantLicenseTestData.SeedLicenseAsync(db, 12, "ENTERPRISE", 5, 5);
        db.TenantUsers.Add(new TenantUser
        {
            TenantId = 12,
            UserId = 100,
            Role = "Owner",
            IsActive = true
        });
        await db.SaveChangesAsync();
        var existing = await CreateUserAsync(users, "existing@example.test");

        var currentTenant = new CurrentTenantStub();
        var service = new TenantUserService(
            db, users, TenantLicenseTestData.CreateService(db, currentTenant));
        var owner = new TenantManagerDto(12, "Owner");

        var created = await service.CreateAsync(owner, new CreateTenantUserRequest(
            "new-member@example.test", "  New Member  ", "Temporary1!", "member"), CancellationToken.None);
        Assert.Equal("New Member", created.DisplayName);
        Assert.Equal("Member", created.Role);
        Assert.True(created.IsActive);

        var added = await service.AddExistingAsync(owner,
            new AddExistingTenantUserRequest(" existing@example.test ", "Admin"), CancellationToken.None);
        Assert.Equal(existing.Id, added.Id);
        Assert.Equal("Admin", added.Role);

        await Assert.ThrowsAsync<TenantUserConflictException>(() =>
            service.AddExistingAsync(owner,
                new AddExistingTenantUserRequest("existing@example.test", "Member"), CancellationToken.None));

        var exception = await Assert.ThrowsAsync<TenantUserValidationException>(() =>
            service.CreateAsync(owner, new CreateTenantUserRequest(
                "bad", "", "short", "Bogus"), CancellationToken.None));
        Assert.Contains("email", exception.Errors.Keys);
        Assert.Contains("displayName", exception.Errors.Keys);
        Assert.Contains("role", exception.Errors.Keys);

        var missingRoleUpdate = await service.UpdateAsync(owner, existing.Id,
            new UpdateTenantUserRequest("Admin", true), CancellationToken.None);
        Assert.NotNull(missingRoleUpdate);
        Assert.Equal("Admin", missingRoleUpdate.Role);

        await Assert.ThrowsAsync<TenantUserConflictException>(() =>
            service.UpdateAsync(owner, 100,
                new UpdateTenantUserRequest("Member", false), CancellationToken.None));
    }

    [Fact]
    public async Task MemberCreationAdditionAndReactivationAreBlockedAtSeatLimit()
    {
        await using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        db.Tenants.Add(new Tenant { Id = 12, Name = "Workspace", Slug = "workspace" });
        await db.SaveChangesAsync();
        await TenantLicenseTestData.SeedLicenseAsync(db, 12, "TRIAL", 2, 1);
        db.TenantUsers.AddRange(
                new TenantUser { TenantId = 12, UserId = 100, Role = "Owner", IsActive = true },
                new TenantUser { TenantId = 12, UserId = 200, Role = "Member", IsActive = false });
        await db.SaveChangesAsync();
        var existing = await CreateUserAsync(users, "existing@example.test");
        var currentTenant = new CurrentTenantStub();
        var service = new TenantUserService(
                db, users, TenantLicenseTestData.CreateService(db, currentTenant));
        var owner = new TenantManagerDto(12, "Owner");

        await Assert.ThrowsAsync<Finora.Application.Licensing.LicenseLimitExceededException>(() =>
                service.CreateAsync(owner, new CreateTenantUserRequest(
                    "new-member@example.test", "New Member", "Temporary1!", "Member"), CancellationToken.None));
        await Assert.ThrowsAsync<Finora.Application.Licensing.LicenseLimitExceededException>(() =>
                service.AddExistingAsync(owner,
                    new AddExistingTenantUserRequest(existing.Email!, "Member"), CancellationToken.None));
        await Assert.ThrowsAsync<Finora.Application.Licensing.LicenseLimitExceededException>(() =>
                service.UpdateAsync(owner, 200,
                    new UpdateTenantUserRequest("Member", true), CancellationToken.None));

        Assert.Equal(1, await db.TenantUsers.IgnoreQueryFilters()
                .CountAsync(item => item.TenantId == 12 && item.IsActive));
        Assert.Equal(3, await db.AuditLogs.IgnoreQueryFilters()
                .CountAsync(item => item.Action == "LicenseLimitDenied"));
    }

    [Fact]
    public async Task RegistrationValidatesAndCreatesTenantCompanyOwnerAndAuditLog()
    {
        await using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await TenantLicenseTestData.SeedCatalogAsync(db);
        db.Currencies.Add(new Currency { Code = "USD", Name = "US Dollar", DecimalPlaces = 2 });
        await db.SaveChangesAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var service = new TenantRegistrationService(db, users, new TokenServiceStub());

        await Assert.ThrowsAsync<RegistrationValidationException>(() =>
            service.RegisterAsync(new TenantRegistrationRequest(
                "", "Bad Slug", "X", "", "ZZZ", "", "bad", ""), CancellationToken.None));

        var result = await service.RegisterAsync(new TenantRegistrationRequest(
            "  Test Workspace  ",
            "Test-Workspace",
            "TEST",
            "Test Legal Name",
            "usd",
            "  Owner Name  ",
            "owner@example.test",
            "StrongPassword1!"), CancellationToken.None);

        Assert.True(result.TenantId > 0);
        Assert.True(result.CompanyId > 0);
        Assert.Equal("registration-token", result.AccessToken);
        var tenant = await db.Tenants.IgnoreQueryFilters().SingleAsync(item => item.Id == result.TenantId);
        Assert.Equal("Test Workspace", tenant.Name);
        Assert.Equal("test-workspace", tenant.Slug);
        var license = await db.TenantLicenses.IgnoreQueryFilters()
            .SingleAsync(item => item.TenantId == result.TenantId);
        Assert.Equal("TRIAL", license.PlanCode);
        Assert.Equal("Trial", license.Status);
        Assert.Equal(license.TrialStartedAt!.Value.AddDays(14), license.ExpiresAt);
        var company = await db.Companies.IgnoreQueryFilters().SingleAsync(item => item.Id == result.CompanyId);
        Assert.Equal("TEST", company.Code);
        Assert.Equal("USD", company.FunctionalCurrencyCode);
        Assert.True(await db.TenantUsers.IgnoreQueryFilters().AnyAsync(item =>
            item.TenantId == result.TenantId && item.Role == "Owner" && item.IsActive));
        Assert.True(await db.AccountGroups.IgnoreQueryFilters()
            .AnyAsync(item => item.TenantId == result.TenantId && item.CompanyId == result.CompanyId));
    }

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddAuthentication();
        services.AddSingleton<ICurrentTenant>(new CurrentTenantStub());
        services.AddDbContext<AppDbContext>(options =>
            options.UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Password.RequireUppercase = true;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();
        return services.BuildServiceProvider();
    }

    private static async Task<ApplicationUser> CreateUserAsync(
        UserManager<ApplicationUser> users,
        string email)
    {
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            DisplayName = "Test User"
        };
        var result = await users.CreateAsync(user, "OldPassword1!");
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
        return user;
    }

    private sealed class CurrentTenantStub : ICurrentTenant
    {
        public long? TenantId => 12;
        public long? UserId => 100;
    }

    private sealed class TokenServiceStub : ITokenService
    {
        public string CreateToken(long userId, string email, long tenantId, string role) =>
            "registration-token";
        public string CreateStoreCustomerToken(long userId, string email, long tenantId, long companyId) =>
            "store-customer-token";
    }

    private sealed class EmailSenderStub : IEmailSender
    {
        public bool IsConfigured => true;
        public bool CanSendEmail => true;
        public Task SendPasswordResetAsync(string email, string resetLink, CancellationToken cancellationToken) =>
            Task.CompletedTask;
        public Task SendEmailAsync(
            string email, string subject, string htmlBody, string textBody, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
