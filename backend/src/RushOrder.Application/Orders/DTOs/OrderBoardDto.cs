namespace RushOrder.Application.Orders.DTOs;

/// <summary>Every open order of the restaurant, oldest first, for the staff's board.</summary>
public record OrderBoardDto(int KitchenTargetMinutes, IReadOnlyList<BoardOrderDto> Orders);

/// <param name="GuestCount">Who sits at the table now; null when nobody counted them.</param>
/// <param name="StatusChangedAt">When the order reached its current status.</param>
/// <param name="IsLate">Still owed by the kitchen and older than the kitchen target.</param>
/// <param name="IsPaid">Paid for while the kitchen still had it.</param>
public record BoardOrderDto(
    Guid Id,
    string OrderNumber,
    Guid TableId,
    string TableName,
    int? GuestCount,
    string Status,
    string Source,
    string? Notes,
    decimal Total,
    string Currency,
    bool IsPaid,
    bool IsLate,
    DateTimeOffset PlacedAt,
    DateTimeOffset StatusChangedAt,
    IReadOnlyList<OrderItemDto> Items);
