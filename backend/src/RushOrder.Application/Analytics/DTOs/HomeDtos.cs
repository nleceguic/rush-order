namespace RushOrder.Application.Analytics.DTOs;

/// <param name="Service">Lunch, Dinner or Closed, on the restaurant's clock.</param>
/// <param name="SalesLastWeek">Same weekday last week, up to the same time of day.</param>
/// <param name="AvgTicketBaseline">Average ticket over the four weeks before today; null when
/// nothing was sold in them.</param>
/// <param name="ActiveOrders">Placed and not yet paid or cancelled.</param>
/// <param name="InKitchenOrders">Confirmed or being prepared.</param>
public sealed record HomeSummaryDto(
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

public sealed record ActiveOrderItemDto(string Name, int Quantity);

/// <param name="IsLate">Still owed by the kitchen and older than the kitchen target.</param>
public sealed record ActiveOrderDto(
    Guid Id,
    string OrderNumber,
    string TableName,
    string Status,
    IReadOnlyList<ActiveOrderItemDto> Items,
    DateTimeOffset PlacedAt,
    bool IsLate);

public sealed record ActiveOrdersBoardDto(int KitchenTargetMinutes, IReadOnlyList<ActiveOrderDto> Orders);

/// <param name="AverageMinutesToday">From being placed to being ready, over the orders ready
/// today; null when none is.</param>
/// <param name="OverTargetNow">Orders the kitchen still owes that are past the target.</param>
public sealed record KitchenPaceDto(
    decimal? AverageMinutesToday,
    int ReadyToday,
    int TargetMinutes,
    int InKitchenNow,
    int OverTargetNow);

public sealed record LowStockProductDto(Guid ProductId, string Name, int Remaining, bool IsAvailable);

/// <param name="Predicted">Units the forecast expects in the hour; null when it has none for it.</param>
public sealed record HourlyDemandDto(int Hour, decimal? Predicted, int Actual);

/// <param name="RecommendedPrep">Units worth having ready for the day, with a safety margin.</param>
public sealed record ForecastProductHighlightDto(Guid ProductId, string Name, decimal PredictedQuantity, decimal RecommendedPrep);

/// <param name="Hours">Each hour with a forecast or a sale today, earliest first, on the
/// restaurant's clock.</param>
/// <param name="HasForecast">False when the forecast job has nothing for today yet; the hours
/// then carry only what was sold.</param>
public sealed record HomeForecastDto(
    IReadOnlyList<HourlyDemandDto> Hours,
    bool HasForecast,
    int? PeakHour,
    decimal? PeakPredicted,
    ForecastProductHighlightDto? TopProduct);
