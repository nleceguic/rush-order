using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using RushOrder.Domain.Events;
using RushOrder.Infrastructure.Hubs;

namespace RushOrder.Infrastructure.EventHandlers;

public sealed class ProductAvailabilityChangedEventHandler : INotificationHandler<ProductAvailabilityChangedEvent>
{
    private readonly IHubContext<RestaurantHub> _restaurantHub;
    private readonly IHubContext<OrderTrackingHub> _orderTrackingHub;
    private readonly ILogger<ProductAvailabilityChangedEventHandler> _logger;

    public ProductAvailabilityChangedEventHandler(
        IHubContext<RestaurantHub> restaurantHub,
        IHubContext<OrderTrackingHub> orderTrackingHub,
        ILogger<ProductAvailabilityChangedEventHandler> logger)
    {
        _restaurantHub = restaurantHub;
        _orderTrackingHub = orderTrackingHub;
        _logger = logger;
    }

    public async Task Handle(ProductAvailabilityChangedEvent notification, CancellationToken cancellationToken)
    {
        try
        {
            var productId = notification.ProductId.ToString();

            // Staff screens and the guests reading this restaurant's menu both need it.
            await _restaurantHub.Clients
                .Group(RestaurantHub.RestaurantGroup(notification.RestaurantId))
                .SendAsync("ProductAvailabilityChanged", productId, notification.IsAvailable, cancellationToken);

            await _orderTrackingHub.Clients
                .Group(OrderTrackingHub.MenuGroup(notification.RestaurantId))
                .SendAsync("ProductAvailabilityChanged", productId, notification.IsAvailable, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send ProductAvailabilityChanged SignalR event for product {ProductId}.", notification.ProductId);
        }
    }
}
