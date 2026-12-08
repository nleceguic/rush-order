using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Orders.Push;

/// <summary>Turns the ready notification off for one browser. Unknown endpoints are ignored.</summary>
public record UnsubscribeFromOrderReadyCommand(Guid OrderId, string Endpoint) : ICommand<Unit>;

public sealed class UnsubscribeFromOrderReadyCommandHandler : IRequestHandler<UnsubscribeFromOrderReadyCommand, Unit>
{
    private readonly IOrderRepository _orders;
    private readonly IOrderPushSubscriptionRepository _subscriptions;
    private readonly IQrSessionContext _session;
    private readonly IUnitOfWork _unitOfWork;

    public UnsubscribeFromOrderReadyCommandHandler(
        IOrderRepository orders,
        IOrderPushSubscriptionRepository subscriptions,
        IQrSessionContext session,
        IUnitOfWork unitOfWork)
    {
        _orders = orders;
        _subscriptions = subscriptions;
        _session = session;
        _unitOfWork = unitOfWork;
    }

    public async Task<Unit> Handle(UnsubscribeFromOrderReadyCommand request, CancellationToken cancellationToken)
    {
        var order = await _orders.GetByIdAsync(request.OrderId, cancellationToken);
        if (order is null || !_session.CanAccessTable(order.TableId))
            throw new NotFoundException(nameof(Order), request.OrderId);

        var existing = await _subscriptions.GetAsync(order.Id, request.Endpoint, cancellationToken);
        if (existing is null) return Unit.Value;

        await _subscriptions.DeleteAsync(existing, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
