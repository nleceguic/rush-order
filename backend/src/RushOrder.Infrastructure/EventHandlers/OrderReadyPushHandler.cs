using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Events;
using RushOrder.Infrastructure.Persistence;
using RushOrder.Infrastructure.Push;

namespace RushOrder.Infrastructure.EventHandlers;

/// <summary>
/// Sends the "your order is ready" web push to every browser that asked for it. The kitchen can
/// take a ready order back and mark it ready again, which notifies again, so the subscriptions are
/// kept until the order is served, paid or cancelled: each one is for one order.
/// </summary>
public sealed class OrderReadyPushHandler : INotificationHandler<OrderStatusChangedEvent>
{
    private readonly AppDbContext _context;
    private readonly AfterCommitActions _afterCommit;
    private readonly IWebPushSender _sender;
    private readonly ILogger<OrderReadyPushHandler> _logger;

    public OrderReadyPushHandler(
        AppDbContext context,
        AfterCommitActions afterCommit,
        IWebPushSender sender,
        ILogger<OrderReadyPushHandler> logger)
    {
        _context = context;
        _afterCommit = afterCommit;
        _sender = sender;
        _logger = logger;
    }

    public async Task Handle(OrderStatusChangedEvent notification, CancellationToken cancellationToken)
    {
        if (notification.NewStatus is not (OrderStatus.Ready or OrderStatus.Served or OrderStatus.Paid or OrderStatus.Cancelled))
            return;

        var subscriptions = await _context.OrderPushSubscriptions
            .IgnoreQueryFilters()
            .Where(s => s.TenantId == notification.TenantId && s.OrderId == notification.OrderId)
            .ToListAsync(cancellationToken);
        if (subscriptions.Count == 0) return;

        if (notification.NewStatus != OrderStatus.Ready)
        {
            // Removed in the save that is already running, like the status history row.
            _context.OrderPushSubscriptions.RemoveRange(subscriptions);
            return;
        }

        if (!_sender.IsConfigured) return;

        var order = await _context.Orders.FindAsync([notification.OrderId], cancellationToken);
        if (order is null) return;

        var table = await _context.Tables
            .IgnoreQueryFilters()
            .Where(t => t.Id == notification.TableId && t.TenantId == notification.TenantId)
            .Select(t => new { t.Name, t.QrCode })
            .FirstOrDefaultAsync(cancellationToken);

        // Opens the tracking screen through the table's QR route, which starts a session of its
        // own when the notification is tapped after the tab was closed.
        var url = table is null
            ? "/"
            : $"/menu/{Uri.EscapeDataString(table.QrCode)}/orders/{notification.OrderId}";

        var deliveries = subscriptions
            .Select(s =>
            {
                var (title, body) = OrderReadyMessages.For(s.Language, order.OrderNumber, table?.Name);
                return (
                    Target: new WebPushTarget(s.Endpoint, s.P256dh, s.Auth),
                    Message: new WebPushMessage(title, body, url, $"order-{notification.OrderId:N}"));
            })
            .ToList();

        _afterCommit.Enqueue(async () =>
        {
            foreach (var (target, message) in deliveries)
            {
                try
                {
                    await _sender.SendAsync(target, message);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Ready push for order {OrderId} failed.", notification.OrderId);
                }
            }
        });
    }
}
