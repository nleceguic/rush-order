using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Orders.Push;

/// <summary>
/// Asks for a web push notification when the order is ready. Sending the same browser again
/// updates its keys instead of adding a second notification.
/// </summary>
public record SubscribeToOrderReadyCommand(
    Guid OrderId,
    string Endpoint,
    string P256dh,
    string Auth,
    string? Language) : ICommand<Unit>;

public sealed class SubscribeToOrderReadyCommandValidator : AbstractValidator<SubscribeToOrderReadyCommand>
{
    public SubscribeToOrderReadyCommandValidator()
    {
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.Endpoint)
            .NotEmpty()
            .MaximumLength(OrderPushSubscription.MaxEndpointLength)
            .Must(e => Uri.TryCreate(e, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            .WithMessage("The push endpoint must be an absolute https URL.");
        RuleFor(x => x.P256dh).NotEmpty().MaximumLength(OrderPushSubscription.MaxKeyLength);
        RuleFor(x => x.Auth).NotEmpty().MaximumLength(OrderPushSubscription.MaxKeyLength);
    }
}

public sealed class SubscribeToOrderReadyCommandHandler : IRequestHandler<SubscribeToOrderReadyCommand, Unit>
{
    private readonly IOrderRepository _orders;
    private readonly IOrderPushSubscriptionRepository _subscriptions;
    private readonly IQrSessionContext _session;
    private readonly IUnitOfWork _unitOfWork;

    public SubscribeToOrderReadyCommandHandler(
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

    public async Task<Unit> Handle(SubscribeToOrderReadyCommand request, CancellationToken cancellationToken)
    {
        var order = await _orders.GetByIdAsync(request.OrderId, cancellationToken);
        if (order is null || !_session.CanAccessTable(order.TableId))
            throw new NotFoundException(nameof(Order), request.OrderId);

        // Past this point the notification would never be sent: say so instead of accepting it.
        if (order.Status is not (OrderStatus.Pending or OrderStatus.Confirmed or OrderStatus.Preparing))
            throw new BusinessRuleException($"The order is already {order.Status}; there is nothing left to notify.");

        var language = request.Language ?? "es";
        var existing = await _subscriptions.GetAsync(order.Id, request.Endpoint, cancellationToken);
        if (existing is not null)
        {
            existing.Renew(request.P256dh, request.Auth, language);
        }
        else
        {
            await _subscriptions.AddAsync(
                OrderPushSubscription.Create(order.TenantId, order.Id, request.Endpoint, request.P256dh, request.Auth, language),
                cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
