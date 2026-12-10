using FluentAssertions;
using Moq;
using RushOrder.Application.Analytics.DTOs;
using RushOrder.Application.Analytics.Queries;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Analytics;

public sealed class GetActiveOrdersBoardQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 18, 42, 0, TimeSpan.Zero);

    private readonly Mock<IHomeAnalyticsRepository> _analytics = new();

    [Fact]
    public async Task Handle_FlagsOnlyOrdersTheKitchenStillOwesPastTheTarget()
    {
        var late = HomeQueryTestData.Order("#0846", "Preparing", Now.AddMinutes(-21), "Mesa 12");
        var onTime = HomeQueryTestData.Order("#0849", "Confirmed", Now.AddMinutes(-9), "Terraza 2");
        var waitingTooLong = HomeQueryTestData.Order("#0850", "Pending", Now.AddMinutes(-19));
        var readyLongAgo = HomeQueryTestData.Order("#0845", "Ready", Now.AddMinutes(-30), "Mesa 7");
        _analytics.Setup(a => a.GetActiveOrdersAsync(TenantDefaults.RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([waitingTooLong, onTime, late, readyLongAgo]);
        _analytics.Setup(a => a.GetOrderItemsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new ActiveOrderItemRow { OrderId = late.Id, Name = "Entrecot", Quantity = 1 },
                new ActiveOrderItemRow { OrderId = late.Id, Name = "Patatas bravas", Quantity = 2 },
                new ActiveOrderItemRow { OrderId = readyLongAgo.Id, Name = "Gazpacho", Quantity = 3 },
            ]);

        var result = await Handler().Handle(new GetActiveOrdersBoardQuery(TenantDefaults.RestaurantId), CancellationToken.None);

        result.KitchenTargetMinutes.Should().Be(18);
        result.Orders.Select(o => (o.OrderNumber, o.IsLate)).Should().Equal(
            ("#0850", true), ("#0849", false), ("#0846", true), ("#0845", false));

        var mesa12 = result.Orders.Single(o => o.OrderNumber == "#0846");
        mesa12.TableName.Should().Be("Mesa 12");
        mesa12.Status.Should().Be("Preparing");
        mesa12.PlacedAt.Should().Be(Now.AddMinutes(-21));
        mesa12.Items.Should().Equal(new ActiveOrderItemDto("Entrecot", 1), new ActiveOrderItemDto("Patatas bravas", 2));
        result.Orders.Single(o => o.OrderNumber == "#0849").Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_NoOpenOrders_DoesNotReadItems()
    {
        _analytics.Setup(a => a.GetActiveOrdersAsync(TenantDefaults.RestaurantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await Handler().Handle(new GetActiveOrdersBoardQuery(TenantDefaults.RestaurantId), CancellationToken.None);

        result.Orders.Should().BeEmpty();
        _analytics.Verify(a => a.GetOrderItemsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private GetActiveOrdersBoardQueryHandler Handler() => new(
        HomeQueryTestData.Restaurants(HomeQueryTestData.Restaurant(kitchenTargetMinutes: 18)).Object,
        _analytics.Object, new FixedTimeProvider(Now));
}
