namespace RushOrder.Domain.Events;

/// <summary>An order was paid for, whatever its kitchen status.</summary>
public sealed record OrderPaidEvent(
    Guid OrderId,
    Guid TenantId,
    Guid RestaurantId,
    Guid TableId) : DomainEvent;
