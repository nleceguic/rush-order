namespace RushOrder.Domain.Events;

/// <summary>A tracked product's stock was set at or below <see cref="Entities.Product.LowStockThreshold"/>.</summary>
public sealed record ProductStockLowEvent(
    Guid ProductId,
    Guid RestaurantId,
    string Name,
    int Remaining) : DomainEvent;
