using FluentValidation;
using MediatR;
using RushOrder.Application.Analytics.DTOs;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Application.Analytics.Queries;

/// <summary>What looks out of the ordinary and no other block of the home screen shows: a table
/// taken for hours, a dish guests keep rating badly, a dish that stopped selling.</summary>
public record GetHomeAlertsQuery(Guid RestaurantId) : IQuery<IReadOnlyList<ActiveAlertDto>>;

public sealed class GetHomeAlertsQueryValidator : AbstractValidator<GetHomeAlertsQuery>
{
    public GetHomeAlertsQueryValidator() => RuleFor(x => x.RestaurantId).NotEmpty();
}

public sealed class GetHomeAlertsQueryHandler : IRequestHandler<GetHomeAlertsQuery, IReadOnlyList<ActiveAlertDto>>
{
    // Late orders, stock and the average ticket have a place of their own on that screen.
    private static readonly string[] Shown = ["negative_ratings_burst", "long_occupation", "sales_drop"];

    private readonly IHomeAnalyticsRepository _analytics;

    public GetHomeAlertsQueryHandler(IHomeAnalyticsRepository analytics) => _analytics = analytics;

    public async Task<IReadOnlyList<ActiveAlertDto>> Handle(GetHomeAlertsQuery request, CancellationToken cancellationToken) =>
        (await _analytics.GetAlertsAsync(request.RestaurantId, cancellationToken))
            .Where(a => Shown.Contains(a.Type))
            .OrderBy(a => Array.IndexOf(Shown, a.Type))
            .ToList();
}
