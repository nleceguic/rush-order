using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.TableServiceRequests.EventHandlers;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Events;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.TableServiceRequests;

public sealed class CloseTableWhenBillPaidHandlerTests
{
    private readonly Mock<ITableServiceRequestRepository> _requests = new();
    private readonly Mock<IOrderRepository> _orders = new();
    private readonly Mock<ITableRepository> _tables = new();
    private readonly CloseTableWhenBillPaidHandler _handler;

    private readonly Table _table = Table.Create(TenantDefaults.TenantId, TenantDefaults.RestaurantId, "Mesa 4", 4);
    private readonly TableServiceRequest _billRequest;

    public CloseTableWhenBillPaidHandlerTests()
    {
        _table.MarkOccupied();
        _billRequest = TableServiceRequest.Create(
            TenantDefaults.TenantId, TenantDefaults.RestaurantId, _table.Id, TableServiceRequestType.RequestBill);
        _requests.Setup(r => r.GetOpenByTableAsync(
                TenantDefaults.TenantId, _table.Id, TableServiceRequestType.RequestBill, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_billRequest);
        _tables.Setup(t => t.GetByIdAsync(_table.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_table);
        _handler = new CloseTableWhenBillPaidHandler(_requests.Object, _orders.Object, _tables.Object);
    }

    private OrderPaidEvent Paid() =>
        new(Guid.NewGuid(), TenantDefaults.TenantId, TenantDefaults.RestaurantId, _table.Id);

    private OrderStatusChangedEvent Closed(OrderStatus status = OrderStatus.Paid) =>
        new(Guid.NewGuid(), TenantDefaults.TenantId, TenantDefaults.RestaurantId, OrderStatus.Served, status, _table.Id);

    private void OpenLeft(bool open) =>
        _orders.Setup(o => o.HasOpenOrdersOnTableAsync(TenantDefaults.TenantId, _table.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(open);

    private void UnpaidLeft(bool unpaid) =>
        _orders.Setup(o => o.HasUnpaidOrdersOnTableAsync(TenantDefaults.TenantId, _table.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(unpaid);

    [Fact]
    public async Task LastOrderPaid_ResolvesTheBillRequest()
    {
        UnpaidLeft(false);

        await _handler.Handle(Paid(), CancellationToken.None);

        _billRequest.Status.Should().Be(TableServiceRequestStatus.Resolved);
        _billRequest.ResolvedByUserId.Should().BeNull();
    }

    [Fact]
    public async Task PayingAlone_LeavesTheTableToTheGuestsStillWaitingForTheirFood()
    {
        UnpaidLeft(false);

        await _handler.Handle(Paid(), CancellationToken.None);

        _table.Status.Should().Be(TableStatus.Occupied);
    }

    [Fact]
    public async Task OrderPaidWhileOthersAreUnpaid_LeavesTheRequestOpen()
    {
        UnpaidLeft(true);

        await _handler.Handle(Paid(), CancellationToken.None);

        _billRequest.Status.Should().Be(TableServiceRequestStatus.Pending);
        _table.Status.Should().Be(TableStatus.Occupied);
    }

    [Fact]
    public async Task SeveralRoundsPaidInOneSave_ResolveTheRequestOnce()
    {
        UnpaidLeft(false);

        await _handler.Handle(Paid(), CancellationToken.None);
        var second = () => _handler.Handle(Paid(), CancellationToken.None);

        await second.Should().NotThrowAsync();
        _billRequest.Status.Should().Be(TableServiceRequestStatus.Resolved);
    }

    [Fact]
    public async Task LastOrderClosed_MarksTheTableForCleaning()
    {
        OpenLeft(false);

        await _handler.Handle(Closed(), CancellationToken.None);

        _table.Status.Should().Be(TableStatus.Cleaning);
    }

    [Fact]
    public async Task OrderClosedWhileAnotherIsStillOpen_LeavesTheTableAsItIs()
    {
        OpenLeft(true);

        await _handler.Handle(Closed(), CancellationToken.None);

        _table.Status.Should().Be(TableStatus.Occupied);
    }

    [Theory]
    [InlineData(OrderStatus.Served)]
    [InlineData(OrderStatus.Ready)]
    [InlineData(OrderStatus.Cancelled)]
    public async Task AnyOtherStatusChange_LeavesTheTableAsItIs(OrderStatus status)
    {
        OpenLeft(false);

        await _handler.Handle(Closed(status), CancellationToken.None);

        _table.Status.Should().Be(TableStatus.Occupied);
        _orders.Verify(o => o.HasOpenOrdersOnTableAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
