namespace RushOrder.Domain.Events;

/// <summary>Dishes were added to or taken off an order after it was placed.</summary>
public sealed record OrderItemsChangedEvent(Guid OrderId, Guid TenantId, Guid RestaurantId) : DomainEvent;
