using RushOrder.Domain.Enums;

namespace RushOrder.Domain.Events;

public sealed record TableServiceRequestCreatedEvent(
    Guid RequestId,
    Guid TenantId,
    Guid RestaurantId,
    Guid TableId,
    TableServiceRequestType Type) : DomainEvent;
