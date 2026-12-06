using System.Text.Json;
using Finora.Application.Abstractions;
using Finora.Application.Ecommerce;
using Finora.Domain.Entities;
using Finora.Infrastructure.Payments;
using Finora.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Finora.Infrastructure.Tests;

public sealed class CommerceStoreCouponTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task CouponPagesReturnServerMetadataAndClampPastTheLastPage()
    {
        await using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await SeedStoreAsync(db, [CreateCoupon("FIRST"), CreateCoupon("SECOND"), CreateCoupon("THIRD")]);
        var service = CreateService(scope.ServiceProvider);

        var page = await service.GetCouponsPageAsync(20, 2, 2, CancellationToken.None);
        var clamped = await service.GetCouponsPageAsync(20, 10, 2, CancellationToken.None);

        Assert.NotNull(page);
        Assert.Equal(2, page.Page);
        Assert.Equal(2, page.PageSize);
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(2, page.TotalPages);
        Assert.Equal("THIRD", Assert.Single(page.Items).Code);
        Assert.NotNull(clamped);
        Assert.Equal(2, clamped.Page);
        Assert.Equal("THIRD", Assert.Single(clamped.Items).Code);
    }

    [Fact]
    public async Task UpdatingAndDeletingCouponsPreservesUnchangedCoupons()
    {
        await using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await SeedStoreAsync(db, [CreateCoupon("FIRST"), CreateCoupon("SECOND"), CreateCoupon("THIRD")]);
        var service = CreateService(scope.ServiceProvider);

        var updated = await service.UpdateCouponAsync(
            20,
            "SECOND",
            CreateCoupon("second-edited") with { DiscountType = "fixed", DiscountValue = 5 },
            CancellationToken.None);
        var deleted = await service.DeleteCouponAsync(20, "FIRST", CancellationToken.None);
        var remaining = await service.GetCouponsPageAsync(20, 1, 25, CancellationToken.None);

        Assert.NotNull(updated);
        Assert.Equal("SECOND-EDITED", updated.Code);
        Assert.True(deleted);
        Assert.NotNull(remaining);
        Assert.Equal(["SECOND-EDITED", "THIRD"], remaining.Items.Select(coupon => coupon.Code));
        Assert.Equal(2, remaining.TotalCount);
    }

    private static CommerceCouponDto CreateCoupon(string code) =>
        new(code, "percentage", 10);

    private static async Task SeedStoreAsync(AppDbContext db, IReadOnlyList<CommerceCouponDto> coupons)
    {
        db.Tenants.Add(new Tenant { Id = 10, Name = "Tenant", Slug = "tenant" });
        db.Companies.Add(new Company
        {
            Id = 20,
            TenantId = 10,
            Code = "C20",
            LegalName = "Company",
            FunctionalCurrencyCode = "USD"
        });
        db.CommerceStoreSettings.Add(new CommerceStoreSettings
        {
            TenantId = 10,
            CompanyId = 20,
            StoreSlug = "store",
            CouponsJson = JsonSerializer.Serialize(coupons, JsonOptions)
        });
        await db.SaveChangesAsync();
    }

    private static CommerceStoreService CreateService(IServiceProvider services) =>
        new(
            services.GetRequiredService<AppDbContext>(),
            services.GetRequiredService<ICurrentTenant>(),
            services.GetRequiredService<IHttpContextAccessor>(),
            null!,
            null!,
            null!);

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddSingleton<ICurrentTenant>(new CurrentTenantStub());
        services.AddDbContext<AppDbContext>(options =>
            options.UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        return services.BuildServiceProvider();
    }

    private sealed class CurrentTenantStub : ICurrentTenant
    {
        public long? TenantId => 10;
        public long? UserId => null;
    }
}
