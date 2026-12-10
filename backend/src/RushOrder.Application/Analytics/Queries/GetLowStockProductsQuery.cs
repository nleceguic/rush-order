using FluentValidation;
using MediatR;
using RushOrder.Application.Analytics.DTOs;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Application.Analytics.Queries;

/// <summary>Stock-tracked products about to run out, or already out and hidden from the menu.</summary>
public record GetLowStockProductsQuery(Guid RestaurantId) : IQuery<IReadOnlyList<LowStockProductDto>>;

public sealed class GetLowStockProductsQueryValidator : AbstractValidator<GetLowStockProductsQuery>
{
    public GetLowStockProductsQueryValidator() => RuleFor(x => x.RestaurantId).NotEmpty();
}

public sealed class GetLowStockProductsQueryHandler
    : IRequestHandler<GetLowStockProductsQuery, IReadOnlyList<LowStockProductDto>>
{
    // The same line the hourly alert monitor draws for "stock bajo".
    public const int Threshold = 5;

    private readonly IHomeAnalyticsRepository _analytics;

    public GetLowStockProductsQueryHandler(IHomeAnalyticsRepository analytics) => _analytics = analytics;

    public async Task<IReadOnlyList<LowStockProductDto>> Handle(
        GetLowStockProductsQuery request, CancellationToken cancellationToken) =>
        (await _analytics.GetLowStockAsync(request.RestaurantId, Threshold, cancellationToken))
            .Select(p => new LowStockProductDto(p.ProductId, p.Name, p.StockQuantity, p.IsAvailable))
            .ToList();
}
