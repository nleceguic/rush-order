using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Restaurants.Commands;
using RushOrder.Application.Tests.Analytics;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Restaurants;

public sealed class UpdateRestaurantSettingsCommandHandlerTests
{
    [Fact]
    public async Task Handle_KeepsTheSettingsTheRequestDoesNotCarry()
    {
        var restaurant = HomeQueryTestData.Restaurant();
        restaurant.UpdateSettings(restaurant.Settings with
        {
            UpsellingEnabled = false, KitchenCapacity = 3, KitchenWarnAfterMinutes = 7, KitchenLateAfterMinutes = 12,
        });

        await new UpdateRestaurantSettingsCommandHandler(
                HomeQueryTestData.Restaurants(restaurant).Object, Mock.Of<IUnitOfWork>())
            .Handle(new UpdateRestaurantSettingsCommand(
                TenantDefaults.RestaurantId, true, true, true, 20, 30, "12:00", "23:00", false, true, false, 25),
                CancellationToken.None);

        restaurant.Settings.OrderAlertAfterMinutes.Should().Be(25);
        (restaurant.Settings.UpsellingEnabled, restaurant.Settings.KitchenCapacity).Should().Be((false, 3));
        (restaurant.Settings.KitchenWarnAfterMinutes, restaurant.Settings.KitchenLateAfterMinutes).Should().Be((7, 12));
    }
}
