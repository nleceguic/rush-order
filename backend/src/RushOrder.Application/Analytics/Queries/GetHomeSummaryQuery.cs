using FluentValidation;
using MediatR;
using RushOrder.Application.Analytics.DTOs;
using RushOrder.Application.Analytics.Home;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Application.Analytics.Queries;

/// <summary>The four figures at the top of the staff home screen, plus the service under way.</summary>
public record GetHomeSummaryQuery(Guid RestaurantId) : IQuery<HomeSummaryDto>;

public sealed class GetHomeSummaryQueryValidator : AbstractValidator<GetHomeSummaryQuery>
{
    public GetHomeSummaryQueryValidator() => RuleFor(x => x.RestaurantId).NotEmpty();
}

public sealed class GetHomeSummaryQueryHandler : IRequestHandler<GetHomeSummaryQuery, HomeSummaryDto>
{
    private readonly IRestaurantRepository _restaurants;
    private readonly IHomeAnalyticsRepository _analytics;
    private readonly TimeProvider _time;

    public GetHomeSummaryQueryHandler(IRestaurantRepository restaurants, IHomeAnalyticsRepository analytics, TimeProvider time)
    {
        _restaurants = restaurants;
        _analytics = analytics;
        _time = time;
    }

    public async Task<HomeSummaryDto> Handle(GetHomeSummaryQuery request, CancellationToken cancellationToken)
    {
        var restaurant = await _restaurants.GetRequiredAsync(request.RestaurantId, cancellationToken);
        var clock = RestaurantClock.For(restaurant, _time.GetUtcNow());
        var row = await _analytics.GetSummaryAsync(request.RestaurantId, clock.SalesWindows(), cancellationToken);

        return new HomeSummaryDto(
            Service: clock.Service(restaurant.Settings.OpeningTime, restaurant.Settings.ClosingTime,
                restaurant.Settings.EffectiveDinnerStartsAt).ToString(),
            Currency: restaurant.Currency,
            SalesToday: row.SalesToday,
            SalesLastWeek: row.SalesLastWeek,
            AvgTicketToday: Average(row.SalesToday, row.OrdersToday) ?? 0m,
            AvgTicketBaseline: Average(row.BaselineRevenue, row.BaselineOrders),
            ActiveOrders: row.NewOrders + row.InKitchenOrders + row.ReadyOrders + row.ServedOrders,
            NewOrders: row.NewOrders,
            InKitchenOrders: row.InKitchenOrders,
            ReadyOrders: row.ReadyOrders,
            ServedOrders: row.ServedOrders,
            TablesOccupied: row.TablesOccupied,
            TablesTotal: row.TablesTotal);
    }

    private static decimal? Average(decimal revenue, int orders) =>
        orders > 0 ? Math.Round(revenue / orders, 2, MidpointRounding.AwayFromZero) : null;
}
