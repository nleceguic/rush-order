using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Orders;

public enum OrderStatus { Pending, Confirmed, Preparing, Ready, Served, Paid, Cancelled }

public sealed record OrderSummaryDto(
    Guid Id,
    string OrderNumber,
    Guid TableId,
    string? TableName,
    OrderStatus Status,
    string Source,
    decimal Total,
    string Currency,
    int ItemCount,
    DateTimeOffset CreatedAt);

public sealed record OrderItemDto(
    Guid Id,
    Guid ProductId,
    string Name,
    decimal UnitPrice,
    string Currency,
    int Quantity,
    string? Notes,
    IReadOnlyList<string> Modifiers,
    decimal LineTotal);

public sealed record OrderDetailDto(
    Guid Id,
    string OrderNumber,
    Guid RestaurantId,
    Guid TableId,
    string? TableName,
    Guid? WaiterId,
    string? WaiterName,
    OrderStatus Status,
    string Source,
    decimal Subtotal,
    decimal TaxAmount,
    decimal DiscountAmount,
    decimal TipAmount,
    decimal Total,
    string Currency,
    string? Notes,
    DateTimeOffset? EstimatedReadyAt,
    string? CancellationReason,
    DateTimeOffset? PaidAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<OrderItemDto> Items);

/// <summary>An open order as the board shows it.</summary>
/// <param name="GuestCount">Who sits at the table now; null when nobody counted them.</param>
/// <param name="StatusChangedAt">When the order reached its current status.</param>
/// <param name="IsPaid">Paid for while the kitchen still had it.</param>
/// <param name="IsUnsent">Placed or moved on here, and the API does not know yet. A new one has no number.</param>
public sealed record BoardOrderDto(
    Guid Id,
    string OrderNumber,
    Guid TableId,
    string TableName,
    int? GuestCount,
    OrderStatus Status,
    string Source,
    string? Notes,
    decimal Total,
    string Currency,
    bool IsPaid,
    DateTimeOffset PlacedAt,
    DateTimeOffset StatusChangedAt,
    IReadOnlyList<OrderItemDto> Items,
    bool IsUnsent = false);

public sealed record OrderBoardDto(int KitchenTargetMinutes, IReadOnlyList<BoardOrderDto> Orders);

public sealed record OrderStatusStepDto(OrderStatus Status, DateTimeOffset ChangedAt);

public sealed record OrderTrackingDto(Guid Id, IReadOnlyList<OrderStatusStepDto> History);

public sealed record NewOrderItem(Guid ProductId, int Quantity, string? Notes, IReadOnlyList<Guid> OptionIds);

public sealed record CreatedOrderDto(Guid OrderId, string OrderNumber);

public sealed class OrdersApiClient : ApiClientBase
{
    public OrdersApiClient(HttpClient http, ILogger<OrdersApiClient> logger) : base(http, logger) { }

    public Task<Result<IReadOnlyList<OrderSummaryDto>>> GetOrdersAsync(
        Guid? restaurantId, OrderStatus? status = null, int page = 1, int pageSize = 50, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<OrderSummaryDto>>(
            Uri("api/v1/orders", ("restaurantId", restaurantId), ("status", status), ("page", page), ("pageSize", pageSize)),
            ct);

    public Task<Result<OrderDetailDto>> GetOrderAsync(Guid orderId, CancellationToken ct = default) =>
        GetAsync<OrderDetailDto>($"api/v1/orders/{orderId}", ct);

    public Task<Result<OrderBoardDto>> GetBoardAsync(Guid? restaurantId, CancellationToken ct = default) =>
        GetAsync<OrderBoardDto>(Uri("api/v1/orders/board", ("restaurantId", restaurantId)), ct);

    /// <summary>When the order reached each of its statuses.</summary>
    public Task<Result<OrderTrackingDto>> GetTrackingAsync(Guid orderId, CancellationToken ct = default) =>
        GetAsync<OrderTrackingDto>($"api/v1/orders/{orderId}/tracking", ct);

    /// <summary>Places an order taken by staff at a table. Sending the same
    /// <paramref name="requestId"/> again returns the order it placed the first time.</summary>
    public Task<Result<CreatedOrderDto>> CreateAsync(
        Guid requestId, Guid tableId, IReadOnlyList<NewOrderItem> items, string? notes, CancellationToken ct = default) =>
        SendAsync<CreatedOrderDto>(HttpMethod.Post, "api/v1/orders", new { tableId, items, notes, source = "Manual", requestId }, ct);

    public Task<Result<Unit>> AddItemAsync(Guid orderId, NewOrderItem item, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Post, $"api/v1/orders/{orderId}/items", item, ct);

    public Task<Result<Unit>> RemoveItemAsync(Guid orderId, Guid itemId, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Delete, $"api/v1/orders/{orderId}/items/{itemId}", null, ct);

    public Task<Result<Unit>> UpdateStatusAsync(Guid orderId, OrderStatus status, string? note = null, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Patch, $"api/v1/orders/{orderId}/status", new { status, note }, ct);

    public Task<Result<Unit>> CancelAsync(Guid orderId, string reason, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Post, $"api/v1/orders/{orderId}/cancel", new { reason }, ct);
}
