using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Orders.Push;
using RushOrder.Domain.Entities;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Orders.Push;

public sealed class SubscribeToOrderReadyCommandHandlerTests
{
    private const string Endpoint = "https://fcm.googleapis.com/fcm/send/abc";

    private readonly Mock<IOrderRepository> _orders = new();
    private readonly Mock<IOrderPushSubscriptionRepository> _subscriptions = new();
    private readonly Mock<IQrSessionContext> _session = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly SubscribeToOrderReadyCommandHandler _handler;

    private readonly Order _order = new OrderBuilder().WithItem().Build();

    public SubscribeToOrderReadyCommandHandlerTests()
    {
        _orders.Setup(o => o.GetByIdAsync(_order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_order);
        _session.Setup(s => s.IsGuest).Returns(true);
        _session.Setup(s => s.TableId).Returns(_order.TableId);
        _handler = new SubscribeToOrderReadyCommandHandler(
            _orders.Object, _subscriptions.Object, _session.Object, _unitOfWork.Object);
    }

    private SubscribeToOrderReadyCommand Command(string language = "es")
        => new(_order.Id, Endpoint, "p256", "auth", language);

    [Fact]
    public async Task Handle_NewBrowser_AddsSubscriptionForTheOrder()
    {
        await _handler.Handle(Command("fr"), CancellationToken.None);

        _subscriptions.Verify(s => s.AddAsync(
            It.Is<OrderPushSubscription>(p => p.OrderId == _order.Id && p.Endpoint == Endpoint
                && p.TenantId == _order.TenantId && p.Language == "fr"),
            It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_SameBrowserAgain_RenewsInsteadOfAdding()
    {
        var existing = OrderPushSubscription.Create(_order.TenantId, _order.Id, Endpoint, "old", "old", "es");
        _subscriptions.Setup(s => s.GetAsync(_order.Id, Endpoint, It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        await _handler.Handle(Command(), CancellationToken.None);

        existing.P256dh.Should().Be("p256");
        _subscriptions.Verify(s => s.AddAsync(It.IsAny<OrderPushSubscription>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_OrderAlreadyReady_IsRejected()
    {
        _order.Confirm();
        _order.StartPreparation();
        _order.MarkReady();

        var act = () => _handler.Handle(Command(), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>();
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_GuestOfAnotherTable_LooksLikeAnUnknownOrder()
    {
        _session.Setup(s => s.TableId).Returns(Guid.NewGuid());

        var act = () => _handler.Handle(Command(), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
