using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Analytics;

public sealed record RevenueStat(decimal Today, decimal Yesterday, decimal ChangePercent);
public sealed record OrderStat(int Total, int Pending, int InProgress, int Completed);
public sealed record CoverStat(int Total, decimal AvgPerTable);
public sealed record TicketStat(decimal Value, decimal ChangePercent);
public sealed record TopProductStat(string Name, int Quantity, decimal Revenue);
public sealed record TableOccupancyStat(decimal Percentage, double AvgDuration);
public sealed record ActiveAlertStat(string Type, string Message, string Severity);

public sealed record DashboardStatsDto(
    RevenueStat Revenue,
    OrderStat Orders,
    CoverStat Covers,
    TicketStat AvgTicket,
    IReadOnlyList<TopProductStat> TopProducts,
    TableOccupancyStat TableOccupancy,
    IReadOnlyList<ActiveAlertStat> ActiveAlerts);

public sealed record TopForecastProduct(Guid ProductId, string Name, decimal PredictedQuantity);
public sealed record ForecastSummary(decimal TotalCovers, int? PeakHour, IReadOnlyList<TopForecastProduct> TopProducts);
public sealed record HourlyForecastPoint(int Hour, decimal PredictedOrders, decimal PredictedRevenue);
public sealed record ProductForecastRow(
    Guid ProductId, string Name, decimal PredictedQuantity, decimal RecommendedPrepQuantity, string Confidence);
public sealed record DemandForecastResult(
    ForecastSummary Summary, IReadOnlyList<HourlyForecastPoint> Hourly, IReadOnlyList<ProductForecastRow> Products);

public sealed record KitchenEta(decimal? AverageMinutes, int SampleSize);

public sealed class AnalyticsApiClient : ApiClientBase
{
    public AnalyticsApiClient(HttpClient http, ILogger<AnalyticsApiClient> logger) : base(http, logger) { }

    public Task<Result<DashboardStatsDto>> GetDashboardAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<DashboardStatsDto>(Uri("api/v1/analytics/dashboard", ("restaurantId", restaurantId)), ct);

    public Task<Result<DemandForecastResult>> GetDemandForecastAsync(
        Guid? restaurantId, DateOnly date, CancellationToken ct = default) =>
        GetAsync<DemandForecastResult>(
            Uri("api/v1/analytics/demand-forecast", ("restaurantId", restaurantId), ("date", date)), ct);

    public Task<Result<KitchenEta>> GetKitchenEtaAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<KitchenEta>(Uri("api/v1/analytics/kitchen-eta", ("restaurantId", restaurantId)), ct);
}
