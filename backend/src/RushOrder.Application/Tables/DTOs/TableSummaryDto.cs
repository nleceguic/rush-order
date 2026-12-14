using RushOrder.Application.Orders.DTOs;

namespace RushOrder.Application.Tables.DTOs;

/// <summary>What staff see about one table: who is sitting there and what is on their bill.</summary>
/// <param name="Orders">Rounds not closed yet, oldest first: unpaid ones and paid ones still to be served.</param>
/// <param name="Total">Sum of the unpaid rounds, taxes included.</param>
public record TableSummaryDto(
    Guid Id,
    string Name,
    int Capacity,
    string? Zone,
    string Status,
    int? GuestCount,
    DateTimeOffset? OccupiedSince,
    string? WaiterName,
    bool BillRequested,
    IReadOnlyList<TableOrderDto> Orders,
    decimal Total,
    string Currency);
