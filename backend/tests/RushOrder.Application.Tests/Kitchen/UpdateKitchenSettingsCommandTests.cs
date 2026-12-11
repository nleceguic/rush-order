using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Kitchen;
using RushOrder.Application.Tests.Analytics;
using RushOrder.Domain.Entities;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Kitchen;

public sealed class UpdateKitchenSettingsCommandTests
{
    private readonly UpdateKitchenSettingsCommandValidator _validator = new();

    private static UpdateKitchenSettingsCommand Command(int warn = 10, int late = 18, params KitchenStationInput[] stations) =>
        new(TenantDefaults.RestaurantId, warn, late, stations);

    [Fact]
    public async Task Handle_KeepsTheStationsThatStay_AddsTheNewOnes_AndDeletesTheRest()
    {
        var starters = Category.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Entrantes");
        var kept = KitchenStation.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Fría", 0, []);
        var dropped = KitchenStation.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Plancha", 1, []);
        var restaurant = HomeQueryTestData.Restaurant();
        restaurant.UpdateSettings(restaurant.Settings with { KitchenCapacity = 5 });

        var stations = new Mock<IKitchenStationRepository>();
        stations.Setup(s => s.GetByRestaurantAsync(TenantDefaults.RestaurantId, It.IsAny<CancellationToken>())).ReturnsAsync([kept, dropped]);
        stations.Setup(s => s.AddAsync(It.IsAny<KitchenStation>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((KitchenStation s, CancellationToken _) => s);
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.GetByRestaurantAsync(TenantDefaults.RestaurantId, It.IsAny<CancellationToken>())).ReturnsAsync([starters]);

        var result = await new UpdateKitchenSettingsCommandHandler(
                HomeQueryTestData.Restaurants(restaurant).Object, stations.Object, categories.Object, Mock.Of<IUnitOfWork>())
            .Handle(Command(8, 15,
                new KitchenStationInput(null, "Caliente", []),
                new KitchenStationInput(kept.Id, "Cuarto frío", [starters.Id, Guid.NewGuid()])), CancellationToken.None);

        result.Stations.Select(s => s.Name).Should().Equal("Caliente", "Cuarto frío");
        result.Stations[1].Id.Should().Be(kept.Id, "terminals point at their station by id");
        result.Stations[1].CategoryIds.Should().Equal([starters.Id], "a category that no longer exists is dropped");
        (result.WarnAfterMinutes, result.LateAfterMinutes).Should().Be((8, 15));
        restaurant.Settings.KitchenCapacity.Should().Be(5, "the other settings keep their value");
        stations.Verify(s => s.DeleteAsync(dropped, It.IsAny<CancellationToken>()), Times.Once);
        stations.Verify(s => s.DeleteAsync(kept, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(10, 18, true)]
    [InlineData(0, 18, false)]
    [InlineData(18, 18, false)]
    [InlineData(10, 121, false)]
    public void Validator_KeepsTheLateThresholdAboveTheWarning(int warn, int late, bool valid) =>
        _validator.Validate(Command(warn, late)).IsValid.Should().Be(valid);

    [Fact]
    public void Validator_RefusesTwoStationsWithTheSameName() =>
        _validator.Validate(Command(10, 18, new KitchenStationInput(null, "Fría", []), new KitchenStationInput(null, "fría ", [])))
            .IsValid.Should().BeFalse();

    [Fact]
    public void Validator_RefusesAStationWithoutName() =>
        _validator.Validate(Command(10, 18, new KitchenStationInput(null, " ", []))).IsValid.Should().BeFalse();
}
