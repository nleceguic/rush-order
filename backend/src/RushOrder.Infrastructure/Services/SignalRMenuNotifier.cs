using Microsoft.AspNetCore.SignalR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Infrastructure.Hubs;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.Infrastructure.Services;

/// <summary>
/// Sends MenuChanged, which carries no data: each screen reads the menu again. The cached public
/// menu is dropped first, so a phone that reads it on hearing this finds the change.
/// </summary>
public sealed class SignalRMenuNotifier : IMenuNotifier
{
    public const string Method = "MenuChanged";

    private readonly AfterCommitActions _afterCommit;
    private readonly IMenuCacheService _cache;
    private readonly IHubContext<RestaurantHub> _restaurantHub;
    private readonly IHubContext<OrderTrackingHub> _trackingHub;

    public SignalRMenuNotifier(
        AfterCommitActions afterCommit,
        IMenuCacheService cache,
        IHubContext<RestaurantHub> restaurantHub,
        IHubContext<OrderTrackingHub> trackingHub)
    {
        _afterCommit = afterCommit;
        _cache = cache;
        _restaurantHub = restaurantHub;
        _trackingHub = trackingHub;
    }

    public void MenuChanged(Guid restaurantId)
    {
        _afterCommit.Enqueue(() => _cache.InvalidateMenuAsync(restaurantId));
        _afterCommit.Enqueue(() => _trackingHub.Clients
            .Group(OrderTrackingHub.MenuGroup(restaurantId))
            .SendAsync(Method, restaurantId.ToString()));
        StaffMenuChanged(restaurantId);
    }

    public void StaffMenuChanged(Guid restaurantId) =>
        _afterCommit.Enqueue(() => _restaurantHub.Clients
            .Group(RestaurantHub.RestaurantGroup(restaurantId))
            .SendAsync(Method, restaurantId.ToString()));
}
