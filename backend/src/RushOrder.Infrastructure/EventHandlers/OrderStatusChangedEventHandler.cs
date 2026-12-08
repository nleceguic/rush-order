using MediatR;
using Microsoft.AspNetCore.SignalR;
using RushOrder.Application.Orders.DTOs;
using RushOrder.Domain.Events;
using RushOrder.Infrastructure.Hubs;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.Infrastructure.EventHandlers;

/// <summary>
/// Tells staff and the guests at the table that an order moved on. Sent once the change is
/// committed: a guest who reads the order again on receiving it must find the new status.
/// </summary>
public sealed class OrderStatusChangedEventHandler : INotificationHandler<OrderStatusChangedEvent>
{
    public const string StaffMethod = "OrderStatusUpdated";
    public const string GuestMethod = "OrderStatusChanged";

    private readonly AppDbContext _context;
    private readonly AfterCommitActions _afterCommit;
    private readonly IHubContext<RestaurantHub> _restaurantHub;
    private readonly IHubContext<OrderTrackingHub> _trackingHub;

    public OrderStatusChangedEventHandler(
        AppDbContext context,
        AfterCommitActions afterCommit,
        IHubContext<RestaurantHub> restaurantHub,
        IHubContext<OrderTrackingHub> trackingHub)
    {
        _context = context;
        _afterCommit = afterCommit;
        _restaurantHub = restaurantHub;
        _trackingHub = trackingHub;
    }

    public async Task Handle(OrderStatusChangedEvent notification, CancellationToken cancellationToken)
    {
        // The order raising the event is tracked by this context, so Find does not query.
        var order = await _context.Orders.FindAsync([notification.OrderId], cancellationToken);
        var changedAt = DateTimeOffset.UtcNow;
        var orderId = notification.OrderId.ToString();
        var update = new OrderTrackingUpdateDto(
            notification.OrderId, notification.NewStatus.ToString(), changedAt, order?.EstimatedReadyAt);

        _afterCommit.Enqueue(async () =>
        {
            await _restaurantHub.Clients
                .Group($"restaurant:{notification.RestaurantId}")
                .SendAsync(StaffMethod, orderId, notification.NewStatus.ToString(), changedAt);

            await _trackingHub.Clients
                .Groups(OrderTrackingHub.TableGroup(notification.TableId), OrderTrackingHub.OrderGroup(notification.OrderId))
                .SendAsync(GuestMethod, update);
        });
    }
}
