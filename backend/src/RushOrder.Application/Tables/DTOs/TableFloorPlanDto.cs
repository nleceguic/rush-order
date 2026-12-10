namespace RushOrder.Application.Tables.DTOs;

/// <param name="Shape">Square or Round.</param>
/// <param name="BillRequested">The guests asked for the bill and nobody has settled it yet.</param>
/// <param name="NextReservationAt">Start of the next booking holding the table today, if any.</param>
public record TableFloorPlanDto(
    Guid Id,
    string Name,
    int Capacity,
    string? Zone,
    string Status,
    double? PositionX,
    double? PositionY,
    int ActiveOrderCount,
    string? CurrentOrderNumber,
    string Shape,
    double Width,
    double Height,
    int? GuestCount,
    DateTimeOffset? OccupiedSince,
    bool BillRequested,
    DateTimeOffset? NextReservationAt);
