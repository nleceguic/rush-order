using FluentValidation;
using MediatR;
using RushOrder.Application.Analytics.DTOs;
using RushOrder.Application.Analytics.Home;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Application.Analytics.Queries;

/// <summary>Today's demand forecast hour by hour beside what has actually been sold, and the
/// forecast's busiest hour and dish. Every hour the restaurant opens is listed, with or without data. Both are counted in units sold, the forecast's own measure.</summary>
public record GetHomeForecastQuery(Guid RestaurantId) : IQuery<HomeForecastDto>;

public sealed class GetHomeForecastQueryValidator : AbstractValidator<GetHomeForecastQuery>
{
    public GetHomeForecastQueryValidator() => RuleFor(x => x.RestaurantId).NotEmpty();
}

public sealed class GetHomeForecastQueryHandler : IRequestHandler<GetHomeForecastQuery, HomeForecastDto>
{
    // The margin the demand forecast endpoint recommends preparing over its prediction.
    private const decimal PrepMargin = 1.1m;

    private readonly IRestaurantRepository _restaurants;
    private readonly IDemandForecastRepository _forecasts;
    private readonly IHomeAnalyticsRepository _analytics;
    private readonly ICurrentTenantService _tenant;
    private readonly TimeProvider _time;

    public GetHomeForecastQueryHandler(
        IRestaurantRepository restaurants, IDemandForecastRepository forecasts, IHomeAnalyticsRepository analytics,
        ICurrentTenantService tenant, TimeProvider time)
    {
        _restaurants = restaurants;
        _forecasts = forecasts;
        _analytics = analytics;
        _tenant = tenant;
        _time = time;
    }

    public async Task<HomeForecastDto> Handle(GetHomeForecastQuery request, CancellationToken cancellationToken)
    {
        var tenantId = _tenant.TenantId ?? throw new UnauthorizedAccessException("Tenant context is required.");
        var restaurant = await _restaurants.GetRequiredAsync(request.RestaurantId, cancellationToken);
        var clock = RestaurantClock.For(restaurant, _time.GetUtcNow());
        var (todayStart, todayEnd) = clock.TodayRange();

        var forecast = await _forecasts.GetForecastRowsAsync(tenantId, request.RestaurantId, clock.Today, null, cancellationToken);
        var sold = await _analytics.GetUnitsSoldByHourAsync(
            request.RestaurantId, todayStart, todayEnd, restaurant.Timezone, cancellationToken);

        var predictedByHour = forecast.GroupBy(r => r.Hour).ToDictionary(g => g.Key, g => g.Sum(r => r.PredictedQuantity));
        var soldByHour = sold.ToDictionary(r => r.Hour, r => r.Units);

        // The whole service is drawn, so the empty hours still to come are visible as such.
        var serviceHours = RestaurantClock.ServiceHours(restaurant.Settings.OpeningTime, restaurant.Settings.ClosingTime);
        var hours = serviceHours.Union(predictedByHour.Keys).Union(soldByHour.Keys)
            .Order()
            .Select(h => new HourlyDemandDto(
                h,
                predictedByHour.TryGetValue(h, out var predicted) ? predicted : null,
                soldByHour.GetValueOrDefault(h)))
            .ToList();

        var peak = predictedByHour.Count > 0 ? predictedByHour.MaxBy(p => p.Value) : (KeyValuePair<int, decimal>?)null;
        var top = forecast
            .GroupBy(r => (r.ProductId, r.Name))
            .Select(g => (g.Key.ProductId, g.Key.Name, Quantity: g.Sum(r => r.PredictedQuantity)))
            .OrderByDescending(p => p.Quantity)
            .Select(p => new ForecastProductHighlightDto(p.ProductId, p.Name, p.Quantity, Math.Ceiling(p.Quantity * PrepMargin)))
            .FirstOrDefault();

        return new HomeForecastDto(hours, predictedByHour.Count > 0, peak?.Key, peak?.Value, top);
    }
}
