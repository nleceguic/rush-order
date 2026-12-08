using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Events;

namespace RushOrder.Application.TableServiceRequests.EventHandlers;

/// <summary>
/// Once the last unpaid order of a table is paid, the guests have settled up: close the open bill
/// request so it leaves the staff's attention list, and mark the table for cleaning. Runs inside
/// the save that pays the order, so everything commits together, whichever path took the payment
/// (the guests' phones through the Stripe webhook or staff at the till).
/// </summary>
public sealed class CloseTableWhenBillPaidHandler : INotificationHandler<OrderPaidEvent>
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

        var table = await _tables.GetByIdAsync(notification.TableId, cancellationToken);
        table?.MarkCleaning();
    }
}
