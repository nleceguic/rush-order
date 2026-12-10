using FluentAssertions;
using Moq;
using RushOrder.Application.Analytics.DTOs;
using RushOrder.Application.Analytics.Home;
using RushOrder.Application.Analytics.Queries;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Analytics;

public sealed class GetHomeForecastQueryHandlerTests
{
    // 19:42 in Madrid, so "today" there is 10 December.
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 18, 42, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 10);

    private readonly Mock<IDemandForecastRepository> _forecasts = new();
    private readonly Mock<IHomeAnalyticsRepository> _analytics = new();
    private readonly Mock<ICurrentTenantService> _tenant = new();

    public GetHomeForecastQueryHandlerTests() => _tenant.Setup(t => t.TenantId).Returns(TenantDefaults.TenantId);

    [Fact]
    public async Task Handle_PutsEachHoursForecastBesideWhatWasSold_AndPicksThePeakAndTopDish()
    {
        var croquetas = Guid.NewGuid();
        var gazpacho = Guid.NewGuid();
        _forecasts.Setup(f => f.GetForecastRowsAsync(TenantDefaults.TenantId, TenantDefaults.RestaurantId, Today, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new ForecastReadRow(croquetas, "Croquetas", 9m, 13, 10m, "High"),
                new ForecastReadRow(gazpacho, "Gazpacho", 6m, 13, 4.5m, "High"),
                new ForecastReadRow(croquetas, "Croquetas", 9m, 21, 20m, "Medium"),
                new ForecastReadRow(gazpacho, "Gazpacho", 6m, 21, 18m, "Medium"),
            ]);
        _analytics.Setup(a => a.GetUnitsSoldByHourAsync(TenantDefaults.RestaurantId, It.IsAny<DateTimeOffset>(),
                It.IsAny<DateTimeOffset>(), "Europe/Madrid", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new HourlyUnitsRow { Hour = 12, Units = 3 }, new HourlyUnitsRow { Hour = 13, Units = 12 }]);

        var result = await Handler().Handle(new GetHomeForecastQuery(TenantDefaults.RestaurantId), CancellationToken.None);

        result.HasForecast.Should().BeTrue();
        // The demo restaurant opens 12:30 to midnight: every one of those hours is listed.
        result.Hours.Select(h => h.Hour).Should().Equal(Enumerable.Range(12, 12));
        result.Hours.Should().Contain([
            new HourlyDemandDto(12, null, 3),
            new HourlyDemandDto(13, 14.5m, 12),
            new HourlyDemandDto(17, null, 0),
            new HourlyDemandDto(21, 38m, 0)]);
        result.PeakHour.Should().Be(21);
        result.PeakPredicted.Should().Be(38m);
        result.TopProduct.Should().Be(new ForecastProductHighlightDto(croquetas, "Croquetas", 30m, 33m));
    }

    [Fact]
    public async Task Handle_ReadsSalesForTheRestaurantsDay()
    {
        var (start, end) = RestaurantClock.For("Europe/Madrid", Now).TodayRange();
        _forecasts.Setup(f => f.GetForecastRowsAsync(TenantDefaults.TenantId, TenantDefaults.RestaurantId, Today, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _analytics.Setup(a => a.GetUnitsSoldByHourAsync(TenantDefaults.RestaurantId, start, end, "Europe/Madrid", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new HourlyUnitsRow { Hour = 14, Units = 7 }]);

        var result = await Handler().Handle(new GetHomeForecastQuery(TenantDefaults.RestaurantId), CancellationToken.None);

        result.HasForecast.Should().BeFalse();
        result.Hours.Should().HaveCount(12).And.Contain(new HourlyDemandDto(14, null, 7));
        result.PeakHour.Should().BeNull();
        result.TopProduct.Should().BeNull();
    }

    private GetHomeForecastQueryHandler Handler() => new(
        HomeQueryTestData.Restaurants(HomeQueryTestData.Restaurant()).Object,
        _forecasts.Object, _analytics.Object, _tenant.Object, new FixedTimeProvider(Now));
}
