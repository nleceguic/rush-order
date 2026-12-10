using FluentValidation;
using MediatR;
using RushOrder.Application.Analytics.Home;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Orders.DTOs;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Orders.Queries;

public record GetOrderBoardQuery(Guid RestaurantId) : IQuery<OrderBoardDto>;

public sealed class GetOrderBoardQueryValidator : AbstractValidator<GetOrderBoardQuery>
{
    public GetOrderBoardQueryValidator() => RuleFor(x => x.RestaurantId).NotEmpty();
}

public sealed class GetOrderBoardQueryHandler : IRequestHandler<GetOrderBoardQuery, OrderBoardDto>
{
    private readonly IRestaurantRepository _restaurants;
    private readonly IOrderRepository _orders;
    private readonly ITableRepository _tables;
    private readonly TimeProvider _time;

    public GetOrderBoardQueryHandler(
        IRestaurantRepository restaurants, IOrderRepository orders, ITableRepository tables, TimeProvider time)
    {
        _restaurants = restaurants;
        _orders = orders;
        _tables = tables;
        _time = time;
    }

    public async Task<OrderBoardDto> Handle(GetOrderBoardQuery request, CancellationToken cancellationToken)
    {
        var restaurant = await _restaurants.GetRequiredAsync(request.RestaurantId, cancellationToken);
        var target = KitchenTarget.MinutesFor(restaurant);

        var orders = await _orders.GetActiveByRestaurantAsync(request.RestaurantId, cancellationToken);
        if (orders.Count == 0) return new OrderBoardDto(target, []);

        var tables = (await _tables.GetByIdsAsync(orders.Select(o => o.TableId).Distinct(), cancellationToken))
            .ToDictionary(t => t.Id);
        var changes = await _orders.GetLastStatusChangesAsync(orders.Select(o => o.Id).ToList(), cancellationToken);

        var now = _time.GetUtcNow();
        return new OrderBoardDto(target, orders
            .OrderBy(o => o.CreatedAt)
            .Select(o => ToDto(o, tables.GetValueOrDefault(o.TableId), changes.GetValueOrDefault(o.Id, o.CreatedAt), now, target))
            .ToList());
    }

    private static BoardOrderDto ToDto(Order order, Table? table, DateTimeOffset changedAt, DateTimeOffset now, int target) => new(
        order.Id,
        order.OrderNumber,
        order.TableId,
        table?.Name ?? string.Empty,
        table?.GuestCount,
        order.Status.ToString(),
        order.Source.ToString(),
        order.Notes,
        order.Total.Amount,
        order.Total.Currency,
        order.IsPaid,
        KitchenTarget.IsLate(order.Status, order.CreatedAt, now, target),
        order.CreatedAt,
        changedAt,
        order.Items.Select(i => new OrderItemDto(
            i.Id,
            i.ProductId,
            i.Name,
            i.UnitPrice.Amount,
            i.UnitPrice.Currency,
            i.Quantity,
            i.Notes,
            i.Modifiers,
            i.LineTotal.Amount)).ToList());
}
