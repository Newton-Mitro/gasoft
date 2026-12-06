using Finora.Application.Abstractions;
using Finora.Application.Authentication;
using Finora.Domain.Entities;
using Finora.Infrastructure.Authentication;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Finora.Infrastructure.Tests;

public sealed class AccountServiceTests
{
    [Fact]
    public async Task ProfileChangesPersistAndInvalidDisplayNamesAreRejected()
    {
        await using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await CreateUserAsync(userManager);
        var service = new AccountService(userManager);

        var profile = await service.UpdateProfileAsync(user.Id, "  New display name  ", CancellationToken.None);

        Assert.Equal("New display name", profile?.DisplayName);
        Assert.Equal("user@example.test", profile?.Email);
        var savedUser = await userManager.FindByIdAsync(user.Id.ToString());
        Assert.Equal("New display name", savedUser?.DisplayName);

        var exception = await Assert.ThrowsAsync<AccountValidationException>(
            () => service.UpdateProfileAsync(user.Id, " ", CancellationToken.None));
        Assert.Contains("displayName", exception.Errors.Keys);
    }

    [Fact]
    public async Task PasswordChangeDistinguishesIncorrectCurrentPasswordAndPersistsSuccess()
    {
        await using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await CreateUserAsync(userManager);
        var service = new AccountService(userManager);

        var rejected = await service.ChangePasswordAsync(user.Id, "WrongPassword1!", "NextPassword2!");

        Assert.NotNull(rejected);
        Assert.Contains("currentPassword", rejected.Keys);
        Assert.Null(await service.ChangePasswordAsync(user.Id, "OldPassword1!", "NextPassword2!"));
        var savedUser = await userManager.FindByIdAsync(user.Id.ToString());
        Assert.True(await userManager.CheckPasswordAsync(savedUser!, "NextPassword2!"));
    }

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICurrentTenant>(new CurrentTenantStub());
        services.AddDbContext<AppDbContext>(options =>
            options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Password.RequireUppercase = true;
            })
            .AddEntityFrameworkStores<AppDbContext>();
        return services.BuildServiceProvider();
    }

    private static async Task<ApplicationUser> CreateUserAsync(UserManager<ApplicationUser> userManager)
    {
        var user = new ApplicationUser
        {
            UserName = "user@example.test",
            Email = "user@example.test",
            DisplayName = "Original name"
        };
        var result = await userManager.CreateAsync(user, "OldPassword1!");
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
        return user;
    }

    private sealed class CurrentTenantStub : ICurrentTenant
    {
        public long? TenantId => null;
        public long? UserId => null;
    }
}
