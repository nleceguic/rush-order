using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Orders.DTOs;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Orders.Queries;

public record GetOrderTrackingQuery(Guid OrderId) : IQuery<OrderTrackingDto?>;

public sealed class GetOrderTrackingQueryHandler : IRequestHandler<GetOrderTrackingQuery, OrderTrackingDto?>
{
    private readonly IOrderRepository _orders;
    private readonly ITableRepository _tables;
    private readonly IQrSessionContext _session;

    public GetOrderTrackingQueryHandler(IOrderRepository orders, ITableRepository tables, IQrSessionContext session)
    {
        _orders = orders;
        _tables = tables;
        _session = session;
    }

    public async Task<OrderTrackingDto?> Handle(GetOrderTrackingQuery request, CancellationToken cancellationToken)
    {
        var order = await _orders.GetByIdAsync(request.OrderId, cancellationToken);
        if (order is null || !_session.CanAccessTable(order.TableId)) return null;

        var table = await _tables.GetByIdAsync(order.TableId, cancellationToken);
        var history = await _orders.GetStatusHistoryAsync(order.Id, cancellationToken);

        return ToDto(order, table, history);
    }

    internal static OrderTrackingDto ToDto(Order order, Table? table, IReadOnlyList<OrderStatusHistory> history)
    {
        // A status can be reached twice only through a correction on the staff side; the guest
        // cares about when it first happened.
        var steps = history
            .OrderBy(h => h.ChangedAt)
            .GroupBy(h => h.ToStatus)
            .Select(g => new OrderStatusStepDto(g.Key.ToString(), g.First().ChangedAt))
            .ToList();

        return new OrderTrackingDto(
            order.Id,
            order.OrderNumber,
            order.TableId,
            table?.Name,
            order.Status.ToString(),
            order.CreatedAt,
            order.EstimatedReadyAt,
            steps);
    }
}
