using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Events;

namespace RushOrder.Application.TableServiceRequests.EventHandlers;

/// <summary>
/// Closes a table once its guests are done. Paying the last unpaid order settles the bill, so the
/// open bill request leaves the staff's attention list. The table itself waits until every order
/// is closed as well: guests who pay as they order are still waiting for their food, and an order
/// paid before it is served only closes when it is served. Runs inside the save that pays or
/// serves the order, so everything commits together, whichever path took the payment (the guests'
/// phones through the Stripe webhook or staff at the till).
/// </summary>
public sealed class CloseTableWhenBillPaidHandler :
    INotificationHandler<OrderPaidEvent>,
    INotificationHandler<OrderStatusChangedEvent>
{
    private readonly ITableServiceRequestRepository _requests;
    private readonly IOrderRepository _orders;
    private readonly ITableRepository _tables;

    public CloseTableWhenBillPaidHandler(
        ITableServiceRequestRepository requests,
        IOrderRepository orders,
        ITableRepository tables)
    {
        _requests = requests;
        _orders = orders;
        _tables = tables;
    }

    public async Task Handle(OrderPaidEvent notification, CancellationToken cancellationToken)
    {
        if (await _orders.HasUnpaidOrdersOnTableAsync(notification.TenantId, notification.TableId, cancellationToken))
            return;

        // Settling a bill of several rounds raises this once per round; the first one closes it.
        var billRequest = await _requests.GetOpenByTableAsync(
            notification.TenantId, notification.TableId, TableServiceRequestType.RequestBill, cancellationToken);
        if (billRequest is not null && billRequest.Status != TableServiceRequestStatus.Resolved)
            billRequest.Resolve(staffUserId: null);
    }

    public async Task Handle(OrderStatusChangedEvent notification, CancellationToken cancellationToken)
    {
        if (notification.NewStatus != OrderStatus.Paid) return;
        if (await _orders.HasOpenOrdersOnTableAsync(notification.TenantId, notification.TableId, cancellationToken))
            return;

        var table = await _tables.GetByIdAsync(notification.TableId, cancellationToken);
        table?.MarkCleaning();
    }
}
