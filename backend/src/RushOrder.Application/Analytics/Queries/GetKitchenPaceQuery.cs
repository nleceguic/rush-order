using FluentValidation;
using MediatR;
using RushOrder.Application.Analytics.DTOs;
using RushOrder.Application.Analytics.Home;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Analytics.Queries;

/// <summary>How fast the kitchen is going today against its target, and how many orders it is
/// late with right now.</summary>
public record GetKitchenPaceQuery(Guid RestaurantId) : IQuery<KitchenPaceDto>;

public sealed class GetKitchenPaceQueryValidator : AbstractValidator<GetKitchenPaceQuery>
{
    public GetKitchenPaceQueryValidator() => RuleFor(x => x.RestaurantId).NotEmpty();
}

public sealed class GetKitchenPaceQueryHandler : IRequestHandler<GetKitchenPaceQuery, KitchenPaceDto>
{
    private readonly IRestaurantRepository _restaurants;
    private readonly IHomeAnalyticsRepository _analytics;
    private readonly TimeProvider _time;

    public GetKitchenPaceQueryHandler(IRestaurantRepository restaurants, IHomeAnalyticsRepository analytics, TimeProvider time)
    {
        _restaurants = restaurants;
        _analytics = analytics;
        _time = time;
    }

    public async Task<KitchenPaceDto> Handle(GetKitchenPaceQuery request, CancellationToken cancellationToken)
    {
        var restaurant = await _restaurants.GetRequiredAsync(request.RestaurantId, cancellationToken);
        var target = KitchenTarget.MinutesFor(restaurant);
        var clock = RestaurantClock.For(restaurant, _time.GetUtcNow());
        var (todayStart, todayEnd) = clock.TodayRange();

        var ready = await _analytics.GetReadyTimesAsync(request.RestaurantId, todayStart, todayEnd, cancellationToken);
        var owed = (await _analytics.GetActiveOrdersAsync(request.RestaurantId, cancellationToken))
            .Select(o => (Status: Enum.Parse<OrderStatus>(o.Status), PlacedAt: HomeRows.Utc(o.CreatedAt)))
            .Where(o => o.Status is OrderStatus.Pending or OrderStatus.Confirmed or OrderStatus.Preparing)
            .ToList();

        return new KitchenPaceDto(
            AverageMinutesToday: ready.Orders > 0 && ready.AverageMinutes is { } avg
                ? Math.Round(avg, 1, MidpointRounding.AwayFromZero)
                : null,
            ReadyToday: ready.Orders,
            TargetMinutes: target,
            InKitchenNow: owed.Count,
            OverTargetNow: owed.Count(o => KitchenTarget.IsLate(o.Status, o.PlacedAt, clock.UtcNow, target)));
    }
}
