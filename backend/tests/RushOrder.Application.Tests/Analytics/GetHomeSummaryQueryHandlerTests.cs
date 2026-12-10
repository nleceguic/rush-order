using FluentAssertions;
using Moq;
using RushOrder.Application.Analytics.Home;
using RushOrder.Application.Analytics.Queries;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Analytics;

public sealed class GetHomeSummaryQueryHandlerTests
{
    // 19:42 in Madrid.
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 18, 42, 0, TimeSpan.Zero);

    private readonly Mock<IHomeAnalyticsRepository> _analytics = new();

    [Fact]
    public async Task Handle_ReportsTodayAgainstLastWeekAndTheFourWeekTicket_OnTheRestaurantsClock()
    {
        var restaurant = HomeQueryTestData.Restaurant();
        var expectedWindows = RestaurantClock.For(restaurant, Now).SalesWindows();
        _analytics.Setup(a => a.GetSummaryAsync(TenantDefaults.RestaurantId, expectedWindows, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HomeSummaryRow
            {
                SalesToday = 1284.50m, OrdersToday = 55,
                SalesLastWeek = 1146.88m,
                BaselineRevenue = 13700m, BaselineOrders = 559,
                NewOrders = 2, InKitchenOrders = 5, ReadyOrders = 3, ServedOrders = 4,
                TablesOccupied = 17, TablesTotal = 25,
            });

        var result = await Handler(restaurant).Handle(new GetHomeSummaryQuery(TenantDefaults.RestaurantId), CancellationToken.None);

        result.Service.Should().Be("Dinner");
        result.Currency.Should().Be("EUR");
        result.SalesToday.Should().Be(1284.50m);
        result.SalesLastWeek.Should().Be(1146.88m);
        result.AvgTicketToday.Should().Be(23.35m);
        result.AvgTicketBaseline.Should().Be(24.51m);
        result.ActiveOrders.Should().Be(14);
        (result.NewOrders, result.InKitchenOrders, result.ReadyOrders, result.ServedOrders).Should().Be((2, 5, 3, 4));
        (result.TablesOccupied, result.TablesTotal).Should().Be((17, 25));
    }

    [Fact]
    public async Task Handle_NothingSold_ReportsNoTicketAndNoBaseline()
    {
        _analytics.Setup(a => a.GetSummaryAsync(TenantDefaults.RestaurantId, It.IsAny<SalesWindows>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HomeSummaryRow());

        var result = await Handler(HomeQueryTestData.Restaurant())
            .Handle(new GetHomeSummaryQuery(TenantDefaults.RestaurantId), CancellationToken.None);

        result.AvgTicketToday.Should().Be(0m);
        result.AvgTicketBaseline.Should().BeNull();
        result.ActiveOrders.Should().Be(0);
    }

    [Fact]
    public async Task Handle_UnknownRestaurant_IsNotFound()
    {
        var handler = new GetHomeSummaryQueryHandler(
            new Mock<IRestaurantRepository>().Object, _analytics.Object, new FixedTimeProvider(Now));

        var act = () => handler.Handle(new GetHomeSummaryQuery(TenantDefaults.RestaurantId), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        _analytics.VerifyNoOtherCalls();
    }

    private GetHomeSummaryQueryHandler Handler(Domain.Entities.Restaurant restaurant) =>
        new(HomeQueryTestData.Restaurants(restaurant).Object, _analytics.Object, new FixedTimeProvider(Now));
}
