using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Tables;

public sealed record TableDto(
    Guid Id,
    Guid RestaurantId,
    string Name,
    int Capacity,
    string? Zone,
    string QrCode,
    string QrUrl,
    string Status,
    double? PositionX,
    double? PositionY,
    DateTimeOffset CreatedAt);

public enum TableShape { Square, Round }

/// <summary>A table as the floor plan draws it. Position and size are plan units: pixels at 100 % zoom.</summary>
/// <param name="Status">Free, Occupied, Reserved or Cleaning.</param>
/// <param name="BillRequested">The guests asked for the bill and it is still open.</param>
/// <param name="NextReservationAt">Start of the next booking holding the table today.</param>
public sealed record FloorPlanTableDto(
    Guid Id,
    string Name,
    int Capacity,
    string? Zone,
    string Status,
    double? PositionX,
    double? PositionY,
    int ActiveOrderCount,
    string? CurrentOrderNumber,
    TableShape Shape,
    double Width,
    double Height,
    int? GuestCount,
    DateTimeOffset? OccupiedSince,
    bool BillRequested,
    DateTimeOffset? NextReservationAt);

/// <summary>One round of a table not closed yet: unpaid, or paid and still to be served.</summary>
public sealed record TableOrderDto(
    Guid Id,
    string OrderNumber,
    string Status,
    decimal Total,
    string Currency,
    DateTimeOffset CreatedAt,
    IReadOnlyList<OrderItemDto> Items,
    bool IsPaid = false);

/// <summary>Who sits at a table and what they owe.</summary>
public sealed record TableSummaryDto(
    Guid Id,
    string Name,
    int Capacity,
    string? Zone,
    string Status,
    int? GuestCount,
    DateTimeOffset? OccupiedSince,
    string? WaiterName,
    bool BillRequested,
    IReadOnlyList<TableOrderDto> Orders,
    decimal Total,
    string Currency);

public sealed record TableLayoutDto(Guid Id, double X, double Y, double Width, double Height, TableShape Shape);

public enum BillSplitMode { Full, Equal, Items }

public enum BillLineState { Unpaid, Reserved, Paid }

public sealed record BillLineDto(
    Guid OrderItemId, Guid OrderId, string Name, int Quantity, IReadOnlyList<string> Modifiers, decimal LineTotal,
    BillLineState State);

/// <summary>What a table owes over all its unpaid rounds.</summary>
/// <param name="Reserved">Being paid from a guest's phone right now.</param>
/// <param name="Remaining">Neither paid nor being paid.</param>
/// <param name="SplitMode">How the bill started being split; null until someone pays a part.</param>
/// <param name="TaxAmount">The VAT already inside the total.</param>
/// <param name="TaxRate">Null if the rounds have different rates.</param>
public sealed record TableBillDto(
    Guid TableId,
    string TableName,
    int Rounds,
    string Currency,
    decimal Total,
    decimal Paid,
    decimal Reserved,
    decimal Remaining,
    BillSplitMode? SplitMode,
    int? SplitParts,
    int EqualSharesTaken,
    IReadOnlyList<BillLineDto> Lines,
    decimal TaxAmount,
    decimal? TaxRate);

public enum TillMethod { Cash, Card }

/// <param name="RequestId">One per charge: sending it again never charges twice.</param>
/// <param name="ExpectedAmount">What the screen showed, without the tip.</param>
public sealed record TillPaymentRequest(
    Guid RequestId, BillSplitMode Mode, int? SplitParts, IReadOnlyList<Guid>? OrderItemIds, decimal TipAmount,
    decimal ExpectedAmount, TillMethod Method);

/// <param name="TicketNumber">Null when nothing was charged or the restaurant has not given its fiscal data.</param>
public sealed record TillPaymentDto(
    Guid PaymentId, decimal Amount, decimal TipAmount, decimal ChargedAmount, decimal Remaining, bool IsSettled,
    string? TicketNumber = null);

public sealed class TablesApiClient : ApiClientBase
{
    public TablesApiClient(HttpClient http, ILogger<TablesApiClient> logger) : base(http, logger) { }

    public Task<Result<IReadOnlyList<TableDto>>> GetTablesAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<TableDto>>(Uri("api/v1/tables", ("restaurantId", restaurantId)), ct);

    public Task<Result<IReadOnlyList<FloorPlanTableDto>>> GetFloorPlanAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<FloorPlanTableDto>>(Uri("api/v1/tables/floorplan", ("restaurantId", restaurantId)), ct);

    public Task<Result<TableSummaryDto>> GetSummaryAsync(Guid tableId, CancellationToken ct = default) =>
        GetAsync<TableSummaryDto>($"api/v1/tables/{tableId}/summary", ct);

    public Task<Result<TableBillDto>> GetBillAsync(Guid tableId, CancellationToken ct = default) =>
        GetAsync<TableBillDto>($"api/v1/tables/{tableId}/bill", ct);

    public Task<Result<TillPaymentDto>> TakePaymentAsync(
        Guid tableId, TillPaymentRequest payment, CancellationToken ct = default) =>
        SendAsync<TillPaymentDto>(HttpMethod.Post, $"api/v1/tables/{tableId}/bill/till-payments", payment, ct);

    public Task<Result<Unit>> OpenAsync(Guid tableId, int guestCount, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Post, $"api/v1/tables/{tableId}/open", new { guestCount }, ct);

    public Task<Result<Unit>> MarkCleanAsync(Guid tableId, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Post, $"api/v1/tables/{tableId}/clean", null, ct);

    public Task<Result<Unit>> MoveAsync(Guid tableId, Guid targetTableId, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Post, $"api/v1/tables/{tableId}/move", new { targetTableId }, ct);

    public Task<Result<Unit>> SaveLayoutAsync(
        Guid restaurantId, IReadOnlyList<TableLayoutDto> tables, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Put, "api/v1/tables/layout", new { restaurantId, tables }, ct);
}
