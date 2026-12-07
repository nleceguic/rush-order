using RushOrder.Domain.Entities;

namespace RushOrder.Application.TableServiceRequests.DTOs;

/// <summary>
/// What staff and guests see of a service request. Staff user ids stay out because the same
/// payload goes to the guest's phone.
/// </summary>
public sealed record TableServiceRequestDto(
    Guid Id,
    Guid RestaurantId,
    Guid TableId,
    string TableName,
    string Type,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AcknowledgedAt,
    DateTimeOffset? ResolvedAt)
{
    public static TableServiceRequestDto From(TableServiceRequest request, string tableName) => new(
        request.Id,
        request.RestaurantId,
        request.TableId,
        tableName,
        request.Type.ToString(),
        request.Status.ToString(),
        request.CreatedAt,
        request.AcknowledgedAt,
        request.ResolvedAt);
}

public sealed record CreateTableServiceRequestResult(TableServiceRequestDto Request, bool Created);
