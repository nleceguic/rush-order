using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Analytics;

/// <param name="Service">Lunch, Dinner or Closed, on the restaurant's clock.</param>
/// <param name="SalesLastWeek">Same weekday last week, up to the same time of day.</param>
/// <param name="AvgTicketBaseline">Average ticket over the four weeks before today; null with no sales in them.</param>
public sealed record HomeSummary(
    string Service,
    string Currency,
    decimal SalesToday,
    decimal SalesLastWeek,
    decimal AvgTicketToday,
    decimal? AvgTicketBaseline,
    int ActiveOrders,
    int NewOrders,
    int InKitchenOrders,
    int ReadyOrders,
    int ServedOrders,
    int TablesOccupied,
    int TablesTotal);

public sealed record ActiveOrderItem(string Name, int Quantity);

/// <param name="Status">The order status as the API names it: Pending, Confirmed, Preparing, Ready or Served.</param>
public sealed record ActiveOrder(
    Guid Id,
    string OrderNumber,
    string TableName,
    string Status,
    IReadOnlyList<ActiveOrderItem> Items,
    DateTimeOffset PlacedAt,
    bool IsLate);

public sealed record ActiveOrdersBoard(int KitchenTargetMinutes, IReadOnlyList<ActiveOrder> Orders);

public sealed record KitchenPace(
    decimal? AverageMinutesToday,
    int ReadyToday,
    int TargetMinutes,
    int InKitchenNow,
    int OverTargetNow);

public sealed record LowStockProduct(Guid ProductId, string Name, int Remaining, bool IsAvailable);

/// <param name="Type">"long_occupation", "negative_ratings_burst" or "sales_drop".</param>
public sealed record HomeAlert(string Type, string Message);

/// <summary>Units of food and drink in one hour of the restaurant's clock.</summary>
public sealed record HourlyDemand(int Hour, decimal? Predicted, int Actual);

public sealed record ForecastProductHighlight(Guid ProductId, string Name, decimal PredictedQuantity, decimal RecommendedPrep);

public sealed record HomeForecast(
    IReadOnlyList<HourlyDemand> Hours,
    bool HasForecast,
    int? PeakHour,
    decimal? PeakPredicted,
    ForecastProductHighlight? TopProduct);

/// <summary>The reads behind the home screen. The API computes each one at call time, so a
/// read right after a hub event includes the change that raised it.</summary>
public sealed class AnalyticsApiClient : ApiClientBase
{
    public AnalyticsApiClient(HttpClient http, ILogger<AnalyticsApiClient> logger) : base(http, logger) { }

    public Task<Result<HomeSummary>> GetHomeSummaryAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<HomeSummary>(Uri("api/v1/analytics/home/summary", ("restaurantId", restaurantId)), ct);

    public Task<Result<ActiveOrdersBoard>> GetActiveOrdersAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<ActiveOrdersBoard>(Uri("api/v1/analytics/home/active-orders", ("restaurantId", restaurantId)), ct);

    public Task<Result<KitchenPace>> GetKitchenPaceAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<KitchenPace>(Uri("api/v1/analytics/home/kitchen-pace", ("restaurantId", restaurantId)), ct);

    public Task<Result<IReadOnlyList<LowStockProduct>>> GetLowStockAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<LowStockProduct>>(Uri("api/v1/analytics/home/low-stock", ("restaurantId", restaurantId)), ct);

    public Task<Result<IReadOnlyList<HomeAlert>>> GetAlertsAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<HomeAlert>>(Uri("api/v1/analytics/home/alerts", ("restaurantId", restaurantId)), ct);

    public Task<Result<HomeForecast>> GetHomeForecastAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<HomeForecast>(Uri("api/v1/analytics/home/forecast", ("restaurantId", restaurantId)), ct);
}
