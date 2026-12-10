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

    public Task<Result<Unit>> UpdateStatusAsync(Guid orderId, OrderStatus status, string? note = null, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Patch, $"api/v1/orders/{orderId}/status", new { status, note }, ct);

    public Task<Result<Unit>> CancelAsync(Guid orderId, string reason, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Post, $"api/v1/orders/{orderId}/cancel", new { reason }, ct);
}
