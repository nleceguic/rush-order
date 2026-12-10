using MediatR;
using Microsoft.AspNetCore.SignalR;
using RushOrder.Domain.Events;
using RushOrder.Infrastructure.Hubs;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.Infrastructure.EventHandlers;

/// <summary>
/// Tells the restaurant's terminals that a table changed state. Sent once the change is
/// committed: terminals reload the floor plan when they hear it and must find the new state.
/// </summary>
public sealed class TableStatusChangedEventHandler : INotificationHandler<TableStatusChangedEvent>
{
    private readonly AfterCommitActions _afterCommit;
    private readonly IHubContext<RestaurantHub> _restaurantHub;

    public TableStatusChangedEventHandler(AfterCommitActions afterCommit, IHubContext<RestaurantHub> restaurantHub)
    {
        _afterCommit = afterCommit;
        _restaurantHub = restaurantHub;
    }

    public Task Handle(TableStatusChangedEvent notification, CancellationToken cancellationToken)
    {
        _afterCommit.Enqueue(() => _restaurantHub.Clients
            .Group(RestaurantHub.RestaurantGroup(notification.RestaurantId))
            .SendAsync("TableStatusChanged", notification.TableId.ToString(), notification.NewStatus.ToString()));
        return Task.CompletedTask;
    }
}
