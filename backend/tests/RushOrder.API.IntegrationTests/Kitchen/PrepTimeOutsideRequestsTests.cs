using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.Kitchen;

/// <summary>
/// The kitchen load monitor recomputes every order's ETA in the background, where no request
/// sets a tenant. It must get the same estimate an order gets when it is placed.
/// </summary>
public sealed class PrepTimeOutsideRequestsTests : IntegrationTestBase
{
    public PrepTimeOutsideRequestsTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public async Task WithoutATenant_TheEtaIsTheSameAsInsideTheRestaurantsRequests()
    {
        Guid restaurantId, tenantId;
        PrepTimeItem item;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.IgnoreQueryFilters()
                .OrderByDescending(p => p.PreparationMinutes)
                .FirstAsync();
            restaurantId = product.RestaurantId;
            tenantId = product.TenantId;
            item = new PrepTimeItem(product.Id, product.PreparationMinutes, 1);
        }

        int inRequest;
        using (var scope = Factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ICurrentTenantService>().BindTenant(tenantId);
            inRequest = await scope.ServiceProvider.GetRequiredService<IPrepTimeService>()
                .GetEtaMinutesAsync(restaurantId, [item]);
        }

        int inBackground;
        using (var scope = Factory.Services.CreateScope())
        {
            inBackground = await scope.ServiceProvider.GetRequiredService<IPrepTimeService>()
                .GetEtaMinutesAsync(restaurantId, [item]);
        }

        inRequest.Should().BeGreaterThan(5, "the slowest dish takes longer than the minimum estimate");
        inBackground.Should().Be(inRequest);
    }
}
