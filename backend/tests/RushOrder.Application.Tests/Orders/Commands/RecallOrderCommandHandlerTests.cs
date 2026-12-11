using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Orders.Commands;
using RushOrder.Application.Tests.Analytics;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Orders.Commands;

public sealed class RecallOrderCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 20, 0, 0, TimeSpan.Zero);

    private readonly Mock<IOrderRepository> _orders = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    private async Task<Order> RecallAsync(Order order, int secondsSinceReady)
    {
        _orders.Setup(r => r.GetByIdAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);
        _orders.Setup(r => r.GetLastStatusChangesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, DateTimeOffset> { [order.Id] = Now.AddSeconds(-secondsSinceReady) });

        await new RecallOrderCommandHandler(_orders.Object, _unitOfWork.Object, new FixedTimeProvider(Now))
            .Handle(new RecallOrderCommand(order.Id), CancellationToken.None);
        return order;
    }

    private static Order ReadyOrder()
    {
        var order = new OrderBuilder().WithItem().Build();
        order.Confirm();
        order.StartPreparation();
        order.MarkReady();
        return order;
    }

    [Fact]
    public async Task Handle_WithinTwoMinutes_SendsItBackToTheKitchen()
    {
        var order = await RecallAsync(ReadyOrder(), secondsSinceReady: 90);

        order.Status.Should().Be(OrderStatus.Preparing);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_AfterTwoMinutes_IsRefusedAndNothingIsSaved()
    {
        var act = () => RecallAsync(ReadyOrder(), secondsSinceReady: 121);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.Code.Should().Be("order.recall_expired");
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_AlreadyServed_IsRefused()
    {
        var order = ReadyOrder();
        order.MarkServed();

        var act = () => RecallAsync(order, secondsSinceReady: 5);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.Code.Should().Be("order.invalid_transition");
    }
}
