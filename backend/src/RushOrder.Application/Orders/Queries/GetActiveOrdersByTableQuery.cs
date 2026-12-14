using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Orders.DTOs;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Orders.Queries;

// --- Query ---

// The table's open bill: every order on it that is neither paid nor cancelled, oldest first,
// so a guest can tell whether they are placing the first round or adding another one.
public record GetActiveOrdersByTableQuery(Guid TableId) : IQuery<IReadOnlyList<TableOrderDto>>;

// --- Handler ---

public sealed class GetActiveOrdersByTableQueryHandler
    : IRequestHandler<GetActiveOrdersByTableQuery, IReadOnlyList<TableOrderDto>>
{
    private readonly IOrderRepository _orderRepository;
    private readonly IQrSessionContext _session;

    public GetActiveOrdersByTableQueryHandler(IOrderRepository orderRepository, IQrSessionContext session)
    {
        _orderRepository = orderRepository;
        _session = session;
    }

    public async Task<IReadOnlyList<TableOrderDto>> Handle(
        GetActiveOrdersByTableQuery request,
        CancellationToken cancellationToken)
    {
        // Answer like an unknown table, as reading another table's order does.
        if (!_session.CanAccessTable(request.TableId))
            throw new NotFoundException(nameof(Table), request.TableId);

        var orders = await _orderRepository.GetActiveByTableAsync(request.TableId, cancellationToken);

        return orders
            .OrderBy(o => o.CreatedAt)
            .Select(ToDto)
            .ToList()
            .AsReadOnly();
    }

    internal static TableOrderDto ToDto(Order order) => new(
        order.Id,
        order.OrderNumber,
        order.Status.ToString(),
        order.Subtotal.Amount,
        order.TaxAmount.Amount,
        order.DiscountAmount.Amount,
        order.Total.Amount,
        order.Total.Currency,
        order.EstimatedReadyAt,
        order.CreatedAt,
        order.Items.Select(i => new OrderItemDto(
            i.Id,
            i.ProductId,
            i.Name,
            i.UnitPrice.Amount,
            i.UnitPrice.Currency,
            i.Quantity,
            i.Notes,
            i.Modifiers,
            i.LineTotal.Amount)).ToList().AsReadOnly(),
        order.IsPaid);
}
