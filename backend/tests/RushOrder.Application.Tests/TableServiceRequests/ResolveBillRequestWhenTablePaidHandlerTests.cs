using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.TableServiceRequests.EventHandlers;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Events;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.TableServiceRequests;

public sealed class ResolveBillRequestWhenTablePaidHandlerTests
{
    private readonly Mock<ITableServiceRequestRepository> _requests = new();
    private readonly Mock<IOrderRepository> _orders = new();
    private readonly ResolveBillRequestWhenTablePaidHandler _handler;

    private static readonly Guid TableId = TenantDefaults.TableId;
    private static readonly Guid PaidOrderId = Guid.NewGuid();

    private readonly TableServiceRequest _billRequest = TableServiceRequest.Create(
        TenantDefaults.TenantId, TenantDefaults.RestaurantId, TableId, TableServiceRequestType.RequestBill);

    public ResolveBillRequestWhenTablePaidHandlerTests()
    {
        _requests.Setup(r => r.GetOpenByTableAsync(
                TenantDefaults.TenantId, TableId, TableServiceRequestType.RequestBill, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_billRequest);
        _handler = new ResolveBillRequestWhenTablePaidHandler(_requests.Object, _orders.Object);
    }

    private static OrderStatusChangedEvent StatusChanged(OrderStatus from, OrderStatus to) =>
        new(PaidOrderId, TenantDefaults.TenantId, TenantDefaults.RestaurantId, from, to, TableId);

    private void OtherOrdersUnpaid(bool unpaid) =>
        _orders.Setup(o => o.HasUnpaidOrdersOnTableAsync(
                TenantDefaults.TenantId, TableId, PaidOrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(unpaid);

    [Fact]
    public async Task LastOrderPaid_ResolvesTheBillRequestAsTheSystem()
    {
        OtherOrdersUnpaid(false);

        await _handler.Handle(StatusChanged(OrderStatus.Served, OrderStatus.Paid), CancellationToken.None);

        _billRequest.Status.Should().Be(TableServiceRequestStatus.Resolved);
        _billRequest.ResolvedByUserId.Should().BeNull();
    }

    [Fact]
    public async Task OrderPaidWhileOthersAreUnpaid_LeavesTheBillRequestOpen()
    {
        OtherOrdersUnpaid(true);

        await _handler.Handle(StatusChanged(OrderStatus.Served, OrderStatus.Paid), CancellationToken.None);

        _billRequest.Status.Should().Be(TableServiceRequestStatus.Pending);
    }

    [Fact]
    public async Task AcknowledgedBillRequest_IsResolvedToo()
    {
        _billRequest.Acknowledge(Guid.NewGuid());
        OtherOrdersUnpaid(false);

        await _handler.Handle(StatusChanged(OrderStatus.Confirmed, OrderStatus.Paid), CancellationToken.None);

        _billRequest.Status.Should().Be(TableServiceRequestStatus.Resolved);
    }

    [Fact]
    public async Task StatusOtherThanPaid_DoesNothing()
    {
        await _handler.Handle(StatusChanged(OrderStatus.Ready, OrderStatus.Served), CancellationToken.None);

        _billRequest.Status.Should().Be(TableServiceRequestStatus.Pending);
        _requests.VerifyNoOtherCalls();
        _orders.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task NoOpenBillRequest_DoesNotCheckOrders()
    {
        _requests.Setup(r => r.GetOpenByTableAsync(
                TenantDefaults.TenantId, TableId, TableServiceRequestType.RequestBill, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TableServiceRequest?)null);

        await _handler.Handle(StatusChanged(OrderStatus.Served, OrderStatus.Paid), CancellationToken.None);

        _orders.VerifyNoOtherCalls();
    }
}
