using FluentValidation;
using MediatR;
using RushOrder.Application.Analytics.Home;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Kitchen;

public record GetKitchenDisplayQuery(Guid RestaurantId) : IQuery<KitchenDisplayDto>;

public sealed class GetKitchenDisplayQueryValidator : AbstractValidator<GetKitchenDisplayQuery>
{
    public GetKitchenDisplayQueryValidator() => RuleFor(x => x.RestaurantId).NotEmpty();
}

public sealed class GetKitchenDisplayQueryHandler : IRequestHandler<GetKitchenDisplayQuery, KitchenDisplayDto>
{
    private readonly IRestaurantRepository _restaurants;
    private readonly IKitchenStationRepository _stations;
    private readonly IOrderRepository _orders;
    private readonly ITableRepository _tables;
    private readonly IProductRepository _products;
    private readonly IHomeAnalyticsRepository _analytics;
    private readonly TimeProvider _time;

    public GetKitchenDisplayQueryHandler(
        IRestaurantRepository restaurants, IKitchenStationRepository stations, IOrderRepository orders,
        ITableRepository tables, IProductRepository products, IHomeAnalyticsRepository analytics, TimeProvider time)
    {
        _restaurants = restaurants;
        _stations = stations;
        _orders = orders;
        _tables = tables;
        _products = products;
        _analytics = analytics;
        _time = time;
    }

    public async Task<KitchenDisplayDto> Handle(GetKitchenDisplayQuery request, CancellationToken cancellationToken)
    {
        var restaurant = await _restaurants.GetRequiredAsync(request.RestaurantId, cancellationToken);
        var settings = KitchenSettingsDto.From(
            restaurant, await _stations.GetByRestaurantAsync(request.RestaurantId, cancellationToken));

        var now = _time.GetUtcNow();
        var (todayStart, todayEnd) = RestaurantClock.For(restaurant, now).TodayRange();
        var readyToday = await _analytics.GetReadyTimesAsync(request.RestaurantId, todayStart, todayEnd, cancellationToken);
        int? average = readyToday is { Orders: > 0, AverageMinutes: { } minutes } ? (int)Math.Round(minutes * 60) : null;

        var orders = await _orders.GetKitchenOrdersAsync(request.RestaurantId, cancellationToken);
        if (orders.Count == 0) return new KitchenDisplayDto(settings, average, [], []);

        var tables = (await _tables.GetByIdsAsync(orders.Select(o => o.TableId).Distinct(), cancellationToken))
            .ToDictionary(t => t.Id, t => t.Name);
        var categories = await _products.GetCategoryIdsAsync(
            orders.SelectMany(o => o.Items).Select(i => i.ProductId).Distinct().ToList(), cancellationToken);

        var ready = orders.Where(o => o.Status == OrderStatus.Ready).ToList();
        var readyAt = await _orders.GetLastStatusChangesAsync(ready.Select(o => o.Id).ToList(), cancellationToken);

        string TableName(Order order) => tables.GetValueOrDefault(order.TableId, string.Empty);
        Guid? CategoryOf(OrderItem item) => categories.TryGetValue(item.ProductId, out var id) ? id : null;

        var tickets = orders
            .Where(o => o.Status != OrderStatus.Ready)
            .OrderBy(o => o.CreatedAt)
            .Select(o => new KitchenTicketDto(
                o.Id, o.OrderNumber, TableName(o), o.Status.ToString(), o.Source.ToString(), o.Notes, o.CreatedAt,
                o.Items.Select(i => new KitchenLineDto(
                    i.Id, i.Name, i.Quantity, i.Notes, i.Modifiers, CategoryOf(i))).ToList()))
            .ToList();

        var recallable = ready
            .Where(o => readyAt.ContainsKey(o.Id) && Order.CanRecall(readyAt[o.Id], now))
            .OrderByDescending(o => readyAt[o.Id])
            .Select(o => new KitchenRecallDto(
                o.Id, o.OrderNumber, TableName(o),
                (int)(Order.RecallWindow - (now - readyAt[o.Id])).TotalSeconds,
                o.Items.Select(CategoryOf).Distinct().ToList()))
            .ToList();

        return new KitchenDisplayDto(settings, average, tickets, recallable);
    }
}
