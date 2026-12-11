using MediatR;
using Microsoft.AspNetCore.SignalR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Events;
using RushOrder.Infrastructure.Hubs;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.Infrastructure.EventHandlers;

/// <summary>Drops the cached menu and tells staff and guests that a dish sold out or came back.
/// All of it after the commit: dropped earlier, the menu could be cached again with the old value.</summary>
public sealed class ProductAvailabilityChangedEventHandler : INotificationHandler<ProductAvailabilityChangedEvent>
{
    private const string Method = "ProductAvailabilityChanged";

    private readonly AfterCommitActions _afterCommit;
    private readonly IMenuCacheService _cache;
    private readonly IHubContext<RestaurantHub> _restaurantHub;
    private readonly IHubContext<OrderTrackingHub> _orderTrackingHub;

    public ProductAvailabilityChangedEventHandler(
        AfterCommitActions afterCommit,
        IMenuCacheService cache,
        IHubContext<RestaurantHub> restaurantHub,
        IHubContext<OrderTrackingHub> orderTrackingHub)
    {
        _afterCommit = afterCommit;
        _cache = cache;
        _restaurantHub = restaurantHub;
        _orderTrackingHub = orderTrackingHub;
    }

    public Task Handle(ProductAvailabilityChangedEvent notification, CancellationToken cancellationToken)
    {
        var productId = notification.ProductId.ToString();

        _afterCommit.Enqueue(() => _cache.InvalidateMenuAsync(notification.RestaurantId));
        _afterCommit.Enqueue(() => _restaurantHub.Clients
            .Group(RestaurantHub.RestaurantGroup(notification.RestaurantId))
            .SendAsync(Method, productId, notification.IsAvailable));
        _afterCommit.Enqueue(() => _orderTrackingHub.Clients
            .Group(OrderTrackingHub.MenuGroup(notification.RestaurantId))
            .SendAsync(Method, productId, notification.IsAvailable));
        return Task.CompletedTask;
    }
}
