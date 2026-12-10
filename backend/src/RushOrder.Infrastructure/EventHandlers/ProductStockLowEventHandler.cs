using MediatR;
using Microsoft.AspNetCore.SignalR;
using RushOrder.Domain.Events;
using RushOrder.Infrastructure.Hubs;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.Infrastructure.EventHandlers;

/// <summary>Tells staff a product is running out. Sent after the commit, so a screen that reads
/// the stock again on hearing it finds the new figure.</summary>
public sealed class ProductStockLowEventHandler : INotificationHandler<ProductStockLowEvent>
{
    private readonly AfterCommitActions _afterCommit;
    private readonly IHubContext<RestaurantHub> _restaurantHub;

    public ProductStockLowEventHandler(AfterCommitActions afterCommit, IHubContext<RestaurantHub> restaurantHub)
    {
        _afterCommit = afterCommit;
        _restaurantHub = restaurantHub;
    }

    public Task Handle(ProductStockLowEvent notification, CancellationToken cancellationToken)
    {
        _afterCommit.Enqueue(() => _restaurantHub.Clients
            .Group(RestaurantHub.RestaurantGroup(notification.RestaurantId))
            .SendAsync("LowStockAlert", notification.ProductId.ToString(), notification.Name, notification.Remaining));
        return Task.CompletedTask;
    }
}
