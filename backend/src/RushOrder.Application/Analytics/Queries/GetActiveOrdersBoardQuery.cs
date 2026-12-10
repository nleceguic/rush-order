using FluentValidation;
using MediatR;
using RushOrder.Application.Analytics.DTOs;
using RushOrder.Application.Analytics.Home;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Analytics.Queries;

/// <summary>Every order still open, newest first, with its dishes and whether the kitchen is late
/// with it.</summary>
public record GetActiveOrdersBoardQuery(Guid RestaurantId) : IQuery<ActiveOrdersBoardDto>;

public sealed class GetActiveOrdersBoardQueryValidator : AbstractValidator<GetActiveOrdersBoardQuery>
{
    public GetActiveOrdersBoardQueryValidator() => RuleFor(x => x.RestaurantId).NotEmpty();
}

public sealed class GetActiveOrdersBoardQueryHandler : IRequestHandler<GetActiveOrdersBoardQuery, ActiveOrdersBoardDto>
{
    private readonly IRestaurantRepository _restaurants;
    private readonly IHomeAnalyticsRepository _analytics;
    private readonly TimeProvider _time;

    public GetActiveOrdersBoardQueryHandler(
        IRestaurantRepository restaurants, IHomeAnalyticsRepository analytics, TimeProvider time)
    {
        _restaurants = restaurants;
        _analytics = analytics;
        _time = time;
    }

    public async Task<ActiveOrdersBoardDto> Handle(GetActiveOrdersBoardQuery request, CancellationToken cancellationToken)
    {
        var restaurant = await _restaurants.GetRequiredAsync(request.RestaurantId, cancellationToken);
        var target = KitchenTarget.MinutesFor(restaurant);
        var now = _time.GetUtcNow();

        var orders = await _analytics.GetActiveOrdersAsync(request.RestaurantId, cancellationToken);
        if (orders.Count == 0) return new ActiveOrdersBoardDto(target, []);

        var items = (await _analytics.GetOrderItemsAsync(orders.Select(o => o.Id).ToList(), cancellationToken))
            .GroupBy(i => i.OrderId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<ActiveOrderItemDto>)g
                .Select(i => new ActiveOrderItemDto(i.Name, i.Quantity))
                .ToList());

        return new ActiveOrdersBoardDto(target, orders
            .Select(o =>
            {
                var placedAt = HomeRows.Utc(o.CreatedAt);
                var status = Enum.Parse<OrderStatus>(o.Status);
                return new ActiveOrderDto(
                    o.Id, o.OrderNumber, o.TableName, o.Status,
                    items.GetValueOrDefault(o.Id, []),
                    placedAt,
                    KitchenTarget.IsLate(status, placedAt, now, target));
            })
            .ToList());
    }
}
