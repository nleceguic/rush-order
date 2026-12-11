using MediatR;
using Microsoft.AspNetCore.SignalR;
using RushOrder.Domain.Events;
using RushOrder.Infrastructure.Hubs;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.Infrastructure.EventHandlers;

/// <summary>Tells staff an order's dishes changed, so the kitchen and the board read it again.
/// Sent after the commit, so they find the new dishes.</summary>
public sealed class OrderItemsChangedEventHandler : INotificationHandler<OrderItemsChangedEvent>
{
    public const string StaffMethod = "OrderItemsChanged";

    private readonly AfterCommitActions _afterCommit;
    private readonly IHubContext<RestaurantHub> _restaurantHub;

    public OrderItemsChangedEventHandler(AfterCommitActions afterCommit, IHubContext<RestaurantHub> restaurantHub)
    {
        _afterCommit = afterCommit;
        _restaurantHub = restaurantHub;
    }

    public Task Handle(OrderItemsChangedEvent notification, CancellationToken cancellationToken)
    {
        _afterCommit.Enqueue(() => _restaurantHub.Clients
            .Group(RestaurantHub.RestaurantGroup(notification.RestaurantId))
            .SendAsync(StaffMethod, notification.OrderId.ToString()));
        return Task.CompletedTask;
    }
}
