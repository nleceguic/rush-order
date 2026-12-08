namespace RushOrder.Application.Orders.DTOs;

/// <summary>
/// What the guest's tracking screen needs to draw itself from scratch: the current state, when
/// each state was reached, and the kitchen's estimate. The screen asks for it on open and after
/// every reconnection, and live updates arrive as <see cref="OrderTrackingUpdateDto"/>.
/// </summary>
public record OrderTrackingDto(
    Guid Id,
    string OrderNumber,
    Guid TableId,
    string? TableName,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EstimatedReadyAt,
    IReadOnlyList<OrderStatusStepDto> History);

/// <summary>One status the order reached and when; the first time it reached it.</summary>
public record OrderStatusStepDto(string Status, DateTimeOffset ChangedAt);

/// <summary>Sent to the guests at the table whenever one of its orders changes status or estimate.</summary>
public record OrderTrackingUpdateDto(
    Guid OrderId,
    string Status,
    DateTimeOffset ChangedAt,
    DateTimeOffset? EstimatedReadyAt);
