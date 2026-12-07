using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RushOrder.Application.TableServiceRequests.DTOs;
using RushOrder.Domain.Events;
using RushOrder.Infrastructure.Hubs;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.Infrastructure.EventHandlers;

/// <summary>
/// Tells the restaurant's staff and the guests at the table about service requests. The payload
/// is read here, inside the save, but sent once the change is committed: staff react to the
/// event by acknowledging the request, and that call must find it in the database.
/// </summary>
public sealed class TableServiceRequestEventHandler :
    INotificationHandler<TableServiceRequestCreatedEvent>,
    INotificationHandler<TableServiceRequestStatusChangedEvent>
{
    public const string CreatedMethod = "ServiceRequestCreated";
    public const string UpdatedMethod = "ServiceRequestUpdated";

    private readonly AppDbContext _context;
    private readonly AfterCommitActions _afterCommit;
    private readonly IHubContext<RestaurantHub> _restaurantHub;
    private readonly IHubContext<OrderTrackingHub> _trackingHub;

    public TableServiceRequestEventHandler(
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

    public Task Handle(TableServiceRequestCreatedEvent notification, CancellationToken cancellationToken)
        => QueueBroadcastAsync(CreatedMethod, notification.RequestId, cancellationToken);

    public Task Handle(TableServiceRequestStatusChangedEvent notification, CancellationToken cancellationToken)
        => QueueBroadcastAsync(UpdatedMethod, notification.RequestId, cancellationToken);

    private async Task QueueBroadcastAsync(string method, Guid requestId, CancellationToken cancellationToken)
    {
        // The request raising the event is tracked by this context, so Find does not query.
        var request = await _context.TableServiceRequests.FindAsync([requestId], cancellationToken);
        if (request is null) return;

        var tableName = await _context.Tables
            .IgnoreQueryFilters()
            .Where(t => t.Id == request.TableId && t.TenantId == request.TenantId)
            .Select(t => t.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var payload = TableServiceRequestDto.From(request, tableName);

        _afterCommit.Enqueue(async () =>
        {
            await _restaurantHub.Clients
                .Group(RestaurantHub.RestaurantGroup(payload.RestaurantId))
                .SendAsync(method, payload);

            await _trackingHub.Clients
                .Group(OrderTrackingHub.TableGroup(payload.TableId))
                .SendAsync(method, payload);
        });
    }
}
