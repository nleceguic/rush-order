using Moq;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Analytics;

internal static class HomeQueryTestData
{
    public static Restaurant Restaurant(int kitchenTargetMinutes = 18, string timezone = "Europe/Madrid")
    {
        var restaurant = Domain.Entities.Restaurant.Create(
            TenantDefaults.TenantId, "Rincón del Chef", "Calle Mayor 1", "+34 600 000 000", "info@rincon.test",
            timezone: timezone);
        restaurant.UpdateSettings(restaurant.Settings with
        {
            OpeningTime = "12:30",
            ClosingTime = "00:00",
            KitchenLateAfterMinutes = kitchenTargetMinutes,
        });
        return restaurant;
    }

    public static Mock<IRestaurantRepository> Restaurants(Restaurant restaurant)
    {
        var mock = new Mock<IRestaurantRepository>();
        mock.Setup(r => r.GetByIdAsync(TenantDefaults.RestaurantId, It.IsAny<CancellationToken>())).ReturnsAsync(restaurant);
        return mock;
    }

    public static ActiveOrderRow Order(string number, string status, DateTimeOffset placedAt, string table = "Mesa 4") => new()
    {
        Id = Guid.NewGuid(),
        OrderNumber = number,
        TableName = table,
        Status = status,
        CreatedAt = placedAt.UtcDateTime,
    };
}
