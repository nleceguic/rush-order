using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Kitchen;

/// <summary>A section of the kitchen and the menu categories it cooks.</summary>
public sealed record KitchenStationDto(Guid Id, string Name, IReadOnlyList<Guid> CategoryIds);

public sealed record KitchenSettingsDto(int WarnAfterMinutes, int LateAfterMinutes, IReadOnlyList<KitchenStationDto> Stations);

/// <param name="CategoryId">Null when the dish is no longer on the menu.</param>
public sealed record KitchenLineDto(
    Guid Id, string Name, int Quantity, string? Notes, IReadOnlyList<string> Modifiers, Guid? CategoryId);

public sealed record KitchenTicketDto(
    Guid Id,
    string OrderNumber,
    string TableName,
    OrderStatus Status,
    string Source,
    string? Notes,
    DateTimeOffset PlacedAt,
    IReadOnlyList<KitchenLineDto> Lines,
    bool IsUnsent = false);

/// <summary>An order marked ready so recently that it can still go back to the kitchen.</summary>
public sealed record KitchenRecallDto(
    Guid OrderId, string OrderNumber, string TableName, int SecondsLeft, IReadOnlyList<Guid?> CategoryIds);

public sealed record KitchenDisplayDto(
    KitchenSettingsDto Settings,
    int? AverageSecondsToday,
    IReadOnlyList<KitchenTicketDto> Tickets,
    IReadOnlyList<KitchenRecallDto> Recallable);

/// <param name="Id">Null for a station that does not exist yet.</param>
public sealed record KitchenStationInput(Guid? Id, string Name, IReadOnlyList<Guid> CategoryIds);

/// <summary>The kitchen screen and its settings. A ticket becomes ready by changing the order's
/// status, through <see cref="OrdersApiClient"/>.</summary>
public sealed class KitchenApiClient : ApiClientBase
{
    public KitchenApiClient(HttpClient http, ILogger<KitchenApiClient> logger) : base(http, logger) { }

    public Task<Result<KitchenDisplayDto>> GetDisplayAsync(Guid restaurantId, CancellationToken ct = default) =>
        GetAsync<KitchenDisplayDto>($"api/v1/restaurants/{restaurantId}/kitchen", ct);

    public Task<Result<KitchenSettingsDto>> GetSettingsAsync(Guid restaurantId, CancellationToken ct = default) =>
        GetAsync<KitchenSettingsDto>($"api/v1/restaurants/{restaurantId}/kitchen/settings", ct);

    /// <summary>Replaces the thresholds and the stations; returns them as saved.</summary>
    public Task<Result<KitchenSettingsDto>> SaveSettingsAsync(
        Guid restaurantId, int warnAfterMinutes, int lateAfterMinutes, IReadOnlyList<KitchenStationInput> stations,
        CancellationToken ct = default) =>
        SendAsync<KitchenSettingsDto>(
            HttpMethod.Put, $"api/v1/restaurants/{restaurantId}/kitchen/settings",
            new { warnAfterMinutes, lateAfterMinutes, stations }, ct);

    public Task<Result<Unit>> RecallAsync(Guid orderId, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Post, $"api/v1/orders/{orderId}/recall", null, ct);
}
