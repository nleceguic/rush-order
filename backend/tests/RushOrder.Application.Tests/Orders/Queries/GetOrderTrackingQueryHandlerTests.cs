using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Orders.Queries;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Orders.Queries;

public sealed class GetOrderTrackingQueryHandlerTests
{
    private readonly Mock<IOrderRepository> _orders = new();
    private readonly Mock<ITableRepository> _tables = new();
    private readonly Mock<IQrSessionContext> _session = new();
    private readonly GetOrderTrackingQueryHandler _handler;

    private readonly Order _order = new OrderBuilder().WithSequenceNumber(851).WithItem().Build();
    private readonly Table _table = Table.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Mesa 4", 4);

    public GetOrderTrackingQueryHandlerTests()
    {
        _orders.Setup(o => o.GetByIdAsync(_order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_order);
        _tables.Setup(t => t.GetByIdAsync(_order.TableId, It.IsAny<CancellationToken>())).ReturnsAsync(_table);
        _handler = new GetOrderTrackingQueryHandler(_orders.Object, _tables.Object, _session.Object);
    }

    private OrderStatusHistory Step(OrderStatus? from, OrderStatus to)
        => OrderStatusHistory.Create(TenantDefaults.TenantId, _order.Id, TenantDefaults.RestaurantId, from, to);

    [Fact]
    public async Task Handle_ReturnsStatusTableAndWhenEachStatusWasFirstReached()
    {
        _session.Setup(s => s.IsGuest).Returns(true);
        _session.Setup(s => s.TableId).Returns(_order.TableId);
        var pending = Step(null, OrderStatus.Pending);
        var confirmed = Step(OrderStatus.Pending, OrderStatus.Confirmed);
        var preparing = Step(OrderStatus.Confirmed, OrderStatus.Preparing);
        var preparingAgain = Step(OrderStatus.Preparing, OrderStatus.Preparing);
        _orders.Setup(o => o.GetStatusHistoryAsync(_order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([pending, confirmed, preparing, preparingAgain]);

        var result = await _handler.Handle(new GetOrderTrackingQuery(_order.Id), CancellationToken.None);

        result.Should().NotBeNull();
        result!.OrderNumber.Should().Be(_order.OrderNumber);
        result.TableName.Should().Be("Mesa 4");
        result.Status.Should().Be("Pending");
        result.History.Select(h => h.Status).Should().Equal("Pending", "Confirmed", "Preparing");
        result.History.Single(h => h.Status == "Preparing").ChangedAt.Should().Be(preparing.ChangedAt);
    }

    [Fact]
    public async Task Handle_GuestOfAnotherTable_GetsNothing()
    {
        _session.Setup(s => s.IsGuest).Returns(true);
        _session.Setup(s => s.TableId).Returns(Guid.NewGuid());

        var result = await _handler.Handle(new GetOrderTrackingQuery(_order.Id), CancellationToken.None);

        result.Should().BeNull();
        _orders.Verify(o => o.GetStatusHistoryAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
