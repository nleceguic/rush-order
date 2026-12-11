namespace RushOrder.Application.Orders.DTOs;

public record OrderTrackingDto(
    Guid Id,
    string Number,
    string Status,
    DateTimeOffset? EstimatedReadyAt,
    DateTimeOffset CreatedAt,
    IReadOnlyList<OrderTrackingItemDto> Items);

public record OrderTrackingItemDto(Guid Id, string Name, int Quantity);
