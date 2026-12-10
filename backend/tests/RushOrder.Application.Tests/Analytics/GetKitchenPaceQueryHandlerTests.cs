using FluentAssertions;
using Moq;
using RushOrder.Application.Analytics.Home;
using RushOrder.Application.Analytics.Queries;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Analytics;

public sealed class GetKitchenPaceQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 18, 42, 0, TimeSpan.Zero);

    private readonly Mock<IHomeAnalyticsRepository> _analytics = new();

    [Fact]
    public async Task Handle_AveragesTodaysReadyOrders_AndCountsTheOnesLateNow()
    {
        var restaurant = HomeQueryTestData.Restaurant(kitchenTargetMinutes: 18);
        var (todayStart, todayEnd) = RestaurantClock.For(restaurant, Now).TodayRange();
        _analytics.Setup(a => a.GetReadyTimesAsync(TenantDefaults.RestaurantId, todayStart, todayEnd, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReadyTimesRow { AverageMinutes = 14.04m, Orders = 37 });
        _analytics.Setup(a => a.GetActiveOrdersAsync(TenantDefaults.RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                HomeQueryTestData.Order("#1", "Pending", Now.AddMinutes(-2)),
                HomeQueryTestData.Order("#2", "Preparing", Now.AddMinutes(-25)),
                HomeQueryTestData.Order("#3", "Confirmed", Now.AddMinutes(-19)),
                HomeQueryTestData.Order("#4", "Ready", Now.AddMinutes(-40)),
                HomeQueryTestData.Order("#5", "Served", Now.AddMinutes(-60)),
            ]);

        var result = await Handler(restaurant).Handle(new GetKitchenPaceQuery(TenantDefaults.RestaurantId), CancellationToken.None);

        result.AverageMinutesToday.Should().Be(14.0m);
        result.ReadyToday.Should().Be(37);
        result.TargetMinutes.Should().Be(18);
        result.InKitchenNow.Should().Be(3);
        result.OverTargetNow.Should().Be(2);
    }

    [Fact]
    public async Task Handle_NothingReadyYet_HasNoAverage()
    {
        _analytics.Setup(a => a.GetReadyTimesAsync(TenantDefaults.RestaurantId, It.IsAny<DateTimeOffset>(),
                It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReadyTimesRow { AverageMinutes = null, Orders = 0 });
        _analytics.Setup(a => a.GetActiveOrdersAsync(TenantDefaults.RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await Handler(HomeQueryTestData.Restaurant())
            .Handle(new GetKitchenPaceQuery(TenantDefaults.RestaurantId), CancellationToken.None);

        result.AverageMinutesToday.Should().BeNull();
        result.ReadyToday.Should().Be(0);
        result.OverTargetNow.Should().Be(0);
    }

    private GetKitchenPaceQueryHandler Handler(Domain.Entities.Restaurant restaurant) =>
        new(HomeQueryTestData.Restaurants(restaurant).Object, _analytics.Object, new FixedTimeProvider(Now));
}
