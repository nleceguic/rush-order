using RushOrder.Domain.Entities;

namespace RushOrder.Application.Kitchen;

/// <param name="CategoryIds">The menu categories whose dishes the station cooks.</param>
public record KitchenStationDto(Guid Id, string Name, IReadOnlyList<Guid> CategoryIds);

/// <param name="WarnAfterMinutes">A ticket waiting this long is getting late.</param>
/// <param name="LateAfterMinutes">A ticket waiting longer than this is late.</param>
public record KitchenSettingsDto(
    int WarnAfterMinutes, int LateAfterMinutes, IReadOnlyList<KitchenStationDto> Stations)
{
    internal static KitchenSettingsDto From(Restaurant restaurant, IEnumerable<KitchenStation> stations) => new(
        restaurant.Settings.EffectiveKitchenWarnAfterMinutes,
        restaurant.Settings.EffectiveKitchenLateAfterMinutes,
        stations.Select(s => new KitchenStationDto(s.Id, s.Name, s.CategoryIds)).ToList());
}

/// <summary>Everything a kitchen screen shows.</summary>
/// <param name="AverageSecondsToday">From placed to ready, over today's orders; null before the first one.</param>
/// <param name="Tickets">What the kitchen still owes, oldest first.</param>
/// <param name="Recallable">Orders marked ready so recently that the kitchen can take them back, newest first.</param>
public record KitchenDisplayDto(
    KitchenSettingsDto Settings,
    int? AverageSecondsToday,
    IReadOnlyList<KitchenTicketDto> Tickets,
    IReadOnlyList<KitchenRecallDto> Recallable);

public record KitchenTicketDto(
    Guid Id,
    string OrderNumber,
    string TableName,
    string Status,
    string Source,
    string? Notes,
    DateTimeOffset PlacedAt,
    IReadOnlyList<KitchenLineDto> Lines);

/// <param name="CategoryId">Null when the dish is no longer on the menu.</param>
public record KitchenLineDto(
    Guid Id,
    string Name,
    int Quantity,
    string? Notes,
    IReadOnlyList<string> Modifiers,
    Guid? CategoryId);

/// <param name="SecondsLeft">How long the order can still be taken back.</param>
/// <param name="CategoryIds">Of its dishes, so a station offers back only what it cooks.</param>
public record KitchenRecallDto(
    Guid OrderId, string OrderNumber, string TableName, int SecondsLeft, IReadOnlyList<Guid?> CategoryIds);
