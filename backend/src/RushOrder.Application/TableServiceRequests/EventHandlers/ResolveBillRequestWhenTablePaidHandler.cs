using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Events;

namespace RushOrder.Application.TableServiceRequests.EventHandlers;

/// <summary>
/// Once the last unpaid order of a table is paid, the guests have their bill: close the open bill
/// request so it leaves the staff's attention list without anyone clearing it by hand. Runs inside
/// the save that marks the order paid, so both changes commit together, whichever path took the
/// payment (card in the PWA, Stripe webhook or staff at the till).
/// </summary>
public sealed class ResolveBillRequestWhenTablePaidHandler : INotificationHandler<OrderStatusChangedEvent>
{
    private readonly ITableServiceRequestRepository _requests;
    private readonly IOrderRepository _orders;

    public ResolveBillRequestWhenTablePaidHandler(
        ITableServiceRequestRepository requests,
        IOrderRepository orders)
    {
        _requests = requests;
        _orders = orders;
    }

    public async Task Handle(OrderStatusChangedEvent notification, CancellationToken cancellationToken)
    {
        if (notification.NewStatus != OrderStatus.Paid) return;

        var billRequest = await _requests.GetOpenByTableAsync(
            notification.TenantId, notification.TableId, TableServiceRequestType.RequestBill, cancellationToken);
        if (billRequest is null) return;

        // The order being paid is still unpaid in the database until this save completes.
        var othersUnpaid = await _orders.HasUnpaidOrdersOnTableAsync(
            notification.TenantId, notification.TableId, excludingOrderId: notification.OrderId, cancellationToken);
        if (othersUnpaid) return;

        billRequest.Resolve(staffUserId: null);
    }
}
