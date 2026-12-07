using RushOrder.Domain.Enums;

namespace RushOrder.Domain.Events;

public sealed record TableServiceRequestStatusChangedEvent(
    Guid RequestId,
    Guid TenantId,
    Guid RestaurantId,
    Guid TableId,
    TableServiceRequestType Type,
    TableServiceRequestStatus NewStatus) : DomainEvent;
