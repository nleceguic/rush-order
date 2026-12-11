using RushOrder.Application.Analytics.DTOs;

namespace RushOrder.Application.Common.Interfaces;

/// <summary>The time ranges the home summary compares, as UTC instants. Each range includes
/// its start and excludes its end.</summary>
public sealed record SalesWindows(
    DateTimeOffset TodayStart,
    DateTimeOffset TodayEnd,
    DateTimeOffset LastWeekStart,
    DateTimeOffset LastWeekEnd,
    DateTimeOffset BaselineStart,
    DateTimeOffset BaselineEnd);

// Dapper fills these through their setters: positional records would need the SQL types to
// match the constructor exactly (COUNT is bigint, not int).

public sealed class HomeSummaryRow
{
    public decimal SalesToday { get; init; }
    public int OrdersToday { get; init; }
    public decimal SalesLastWeek { get; init; }
    public decimal BaselineRevenue { get; init; }
    public int BaselineOrders { get; init; }
    public int NewOrders { get; init; }
    public int InKitchenOrders { get; init; }
    public int ReadyOrders { get; init; }
    public int ServedOrders { get; init; }
    public int TablesOccupied { get; init; }
    public int TablesTotal { get; init; }
}

public sealed class ActiveOrderRow
{
    public Guid Id { get; init; }
    public string OrderNumber { get; init; } = string.Empty;
    public string TableName { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
}

public sealed class ActiveOrderItemRow
{
    public Guid OrderId { get; init; }
    public string Name { get; init; } = string.Empty;
    public int Quantity { get; init; }
}

public sealed class ReadyTimesRow
{
    public decimal? AverageMinutes { get; init; }
    public int Orders { get; init; }
}

public sealed class LowStockRow
{
    public Guid ProductId { get; init; }
    public string Name { get; init; } = string.Empty;
    public int StockQuantity { get; init; }
    public bool IsAvailable { get; init; }
}

public sealed class HourlyUnitsRow
{
    public int Hour { get; init; }
    public int Units { get; init; }
}

/// <summary>Reads behind the staff home screen. Every figure is computed in the database at call
/// time, without caching: the screen refreshes on each hub event and must show the order that
/// caused it.</summary>
public interface IHomeAnalyticsRepository
{
    Task<HomeSummaryRow> GetSummaryAsync(Guid restaurantId, SalesWindows windows, CancellationToken cancellationToken = default);

    /// <summary>Orders not yet paid or cancelled, newest first, whatever day they were placed.</summary>
    Task<IReadOnlyList<ActiveOrderRow>> GetActiveOrdersAsync(Guid restaurantId, CancellationToken cancellationToken = default);

    /// <summary>The lines of the given orders, in the order they were added.</summary>
    Task<IReadOnlyList<ActiveOrderItemRow>> GetOrderItemsAsync(
        IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default);

    /// <summary>How long orders that first became ready in the range took from being placed.</summary>
    Task<ReadyTimesRow> GetReadyTimesAsync(
        Guid restaurantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);

    /// <summary>Stock-tracked products with at most <paramref name="threshold"/> units left,
    /// fewest first.</summary>
    Task<IReadOnlyList<LowStockRow>> GetLowStockAsync(
        Guid restaurantId, int threshold, CancellationToken cancellationToken = default);

    /// <summary>Everything out of the ordinary at the restaurant right now.</summary>
    Task<IReadOnlyList<ActiveAlertDto>> GetAlertsAsync(Guid restaurantId, CancellationToken cancellationToken = default);

    /// <summary>Units sold per hour of the restaurant's clock, for orders placed in the range.</summary>
    Task<IReadOnlyList<HourlyUnitsRow>> GetUnitsSoldByHourAsync(
        Guid restaurantId, DateTimeOffset from, DateTimeOffset to, string timezone,
        CancellationToken cancellationToken = default);
}
