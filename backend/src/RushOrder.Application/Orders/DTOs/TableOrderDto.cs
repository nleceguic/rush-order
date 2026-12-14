namespace RushOrder.Application.Orders.DTOs;

// What every guest holding the table's session may see of the orders on that table: each round
// of the shared bill, without the staff or customer ids an OrderDetailDto carries.
public record TableOrderDto(
    Guid Id,
    string OrderNumber,
    string Status,
    decimal Subtotal,
    decimal TaxAmount,
    decimal DiscountAmount,
    decimal Total,
    string Currency,
    DateTimeOffset? EstimatedReadyAt,
    DateTimeOffset CreatedAt,
    IReadOnlyList<OrderItemDto> Items,
    bool IsPaid);
