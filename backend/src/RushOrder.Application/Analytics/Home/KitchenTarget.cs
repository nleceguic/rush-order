using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Analytics.Home;

/// <summary>How long an order may take from being placed to being ready. The limit is
/// the one that turns a ticket red on the kitchen screen: past it, staff are told the order is late.</summary>
public static class KitchenTarget
{
    public static int MinutesFor(Restaurant restaurant) => restaurant.Settings.EffectiveKitchenLateAfterMinutes;

    /// <summary>Only orders the kitchen still owes can be late: once ready, the wait is on the floor.</summary>
    public static bool IsLate(OrderStatus status, DateTimeOffset placedAt, DateTimeOffset now, int targetMinutes) =>
        status is OrderStatus.Pending or OrderStatus.Confirmed or OrderStatus.Preparing
        && now - placedAt > TimeSpan.FromMinutes(targetMinutes);
}
