using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Kitchen;

/// <summary>What the kitchen display needs. The API has no kitchen endpoints of its own: the
/// queue is the restaurant's active orders, and a ticket moves by changing the order status.</summary>
public sealed class KitchenApiClient : ApiClientBase
{
    private static readonly OrderStatus[] KitchenStatuses =
        [OrderStatus.Pending, OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready];

    public KitchenApiClient(HttpClient http, ILogger<KitchenApiClient> logger) : base(http, logger) { }

    /// <summary>Active orders with their items, oldest first. The order list carries no items,
    /// so each active order is fetched in detail; there is no bulk endpoint for that.</summary>
    public async Task<Result<IReadOnlyList<OrderDetailDto>>> GetQueueAsync(Guid? restaurantId, CancellationToken ct = default)
    {
        var summaries = await GetAsync<IReadOnlyList<OrderSummaryDto>>(
            Uri("api/v1/orders", ("restaurantId", restaurantId), ("pageSize", 200)), ct);
        if (!summaries.IsSuccess) return Result<IReadOnlyList<OrderDetailDto>>.Fail(summaries.Error!);

        var tickets = new List<OrderDetailDto>();
        foreach (var summary in summaries.Value!.Where(o => KitchenStatuses.Contains(o.Status)).OrderBy(o => o.CreatedAt))
        {
            var detail = await GetAsync<OrderDetailDto>($"api/v1/orders/{summary.Id}", ct);
            if (!detail.IsSuccess) return Result<IReadOnlyList<OrderDetailDto>>.Fail(detail.Error!);
            tickets.Add(detail.Value!);
        }
        return Result<IReadOnlyList<OrderDetailDto>>.Ok(tickets);
    }

    public Task<Result<Unit>> StartPreparingAsync(Guid orderId, CancellationToken ct = default) =>
        SetStatusAsync(orderId, OrderStatus.Preparing, ct);

    public Task<Result<Unit>> MarkReadyAsync(Guid orderId, CancellationToken ct = default) =>
        SetStatusAsync(orderId, OrderStatus.Ready, ct);

    private Task<Result<Unit>> SetStatusAsync(Guid orderId, OrderStatus status, CancellationToken ct) =>
        SendWithoutResultAsync(HttpMethod.Patch, $"api/v1/orders/{orderId}/status", new { status, note = (string?)null }, ct);
}
