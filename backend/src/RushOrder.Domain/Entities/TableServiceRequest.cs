using RushOrder.Domain.Common;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Events;

namespace RushOrder.Domain.Entities;

/// <summary>
/// A guest asking the staff for something from their table: a waiter, or the bill.
/// It stays open until someone resolves it; acknowledging it tells the guest it was seen.
/// </summary>
public sealed class TableServiceRequest : TenantEntity
{
    public Guid RestaurantId { get; private set; }
    public Guid TableId { get; private set; }
    public TableServiceRequestType Type { get; private set; }
    public TableServiceRequestStatus Status { get; private set; } = TableServiceRequestStatus.Pending;
    public DateTimeOffset? AcknowledgedAt { get; private set; }
    public Guid? AcknowledgedByUserId { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    /// <summary>Null when the request was resolved by the system, e.g. the bill request once the table pays.</summary>
    public Guid? ResolvedByUserId { get; private set; }

    public bool IsOpen => Status != TableServiceRequestStatus.Resolved;

    private TableServiceRequest() { } // EF Core

    private TableServiceRequest(
        Guid tenantId,
        Guid restaurantId,
        Guid tableId,
        TableServiceRequestType type) : base(tenantId)
    {
        if (restaurantId == Guid.Empty)
            throw new ArgumentException("RestaurantId cannot be empty.", nameof(restaurantId));
        if (tableId == Guid.Empty)
            throw new ArgumentException("TableId cannot be empty.", nameof(tableId));
        if (!Enum.IsDefined(type))
            throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown service request type.");

        RestaurantId = restaurantId;
        TableId = tableId;
        Type = type;
    }

    public static TableServiceRequest Create(
        Guid tenantId,
        Guid restaurantId,
        Guid tableId,
        TableServiceRequestType type)
    {
        var request = new TableServiceRequest(tenantId, restaurantId, tableId, type);
        request.RaiseDomainEvent(new TableServiceRequestCreatedEvent(
            request.Id, tenantId, restaurantId, tableId, type));
        return request;
    }

    public void Acknowledge(Guid staffUserId)
    {
        if (staffUserId == Guid.Empty)
            throw new ArgumentException("StaffUserId cannot be empty.", nameof(staffUserId));
        if (Status != TableServiceRequestStatus.Pending)
            throw new InvalidOperationException($"Cannot acknowledge a service request in status {Status}.");

        AcknowledgedAt = DateTimeOffset.UtcNow;
        AcknowledgedByUserId = staffUserId;
        SetStatus(TableServiceRequestStatus.Acknowledged);
    }

    /// <summary>Follows the guests when they change tables, so the request still points at them.</summary>
    public void MoveToTable(Guid tableId)
    {
        if (tableId == Guid.Empty) throw new ArgumentException("TableId cannot be empty.", nameof(tableId));
        if (!IsOpen) throw new InvalidOperationException("A resolved request cannot move.");
        TableId = tableId;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Closes the request. Staff may resolve it without acknowledging it first, for instance
    /// when they walk straight to the table.
    /// </summary>
    public void Resolve(Guid? staffUserId)
    {
        if (staffUserId == Guid.Empty)
            throw new ArgumentException("StaffUserId cannot be empty.", nameof(staffUserId));
        if (Status == TableServiceRequestStatus.Resolved)
            throw new InvalidOperationException("The service request is already resolved.");

        ResolvedAt = DateTimeOffset.UtcNow;
        ResolvedByUserId = staffUserId;
        SetStatus(TableServiceRequestStatus.Resolved);
    }

    private void SetStatus(TableServiceRequestStatus newStatus)
    {
        Status = newStatus;
        UpdatedAt = DateTimeOffset.UtcNow;
        RaiseDomainEvent(new TableServiceRequestStatusChangedEvent(
            Id, TenantId, RestaurantId, TableId, Type, newStatus));
    }
}
