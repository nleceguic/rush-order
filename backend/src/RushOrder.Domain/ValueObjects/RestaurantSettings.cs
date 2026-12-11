namespace RushOrder.Domain.ValueObjects;

public sealed record RestaurantSettings
{
    public bool OnlineOrderingEnabled { get; init; } = true;
    public bool TableOrderingEnabled { get; init; } = true;
    public bool ReservationsEnabled { get; init; } = true;
    public int MaxReservationPartySize { get; init; } = 20;
    public int ReservationSlotMinutes { get; init; } = 30;
    public string OpeningTime { get; init; } = "09:00";
    public string ClosingTime { get; init; } = "23:00";

    // The kitchen often stops taking orders before the dining room closes. Null means it
    // follows OpeningTime and ClosingTime. A closing time earlier than the opening time
    // means the kitchen closes after midnight.
    public string? KitchenOpeningTime { get; init; }
    public string? KitchenClosingTime { get; init; }

    public string EffectiveKitchenOpeningTime => KitchenOpeningTime ?? OpeningTime;
    public string EffectiveKitchenClosingTime => KitchenClosingTime ?? ClosingTime;

    // Where the day's first service ends and dinner begins, for screens that show which
    // service is running. Null means 17:00, the usual split for Spanish lunch and dinner.
    public string? DinnerStartsAt { get; init; }

    public string EffectiveDinnerStartsAt => DinnerStartsAt ?? "17:00";
    public bool AutoConfirmOrders { get; init; } = false;
    public bool PrintReceiptByDefault { get; init; } = true;
    public bool KitchenDisplayEnabled { get; init; } = false;

    // How long a ticket waits on the kitchen screen before it turns yellow and then red. Past
    // the second one the order counts as late on every staff screen.
    // Nullable because restaurants saved before these settings existed do not carry them.
    public int? KitchenWarnAfterMinutes { get; init; }
    public int? KitchenLateAfterMinutes { get; init; }

    public int EffectiveKitchenWarnAfterMinutes => KitchenWarnAfterMinutes ?? 10;
    public int EffectiveKitchenLateAfterMinutes => KitchenLateAfterMinutes ?? 18;

    // Checkout-time upselling nudges ("¿Olvidaste el postre?", etc.) — recommendation
    // rails in the product sheet / cart drawer are considered core UX and always on.
    public bool UpsellingEnabled { get; init; } = true;

    // How many orders the kitchen can realistically prepare in parallel —
    // used as the denominator in the kitchen_load_factor for ETA prediction.
    public int KitchenCapacity { get; init; } = 8;

    public static RestaurantSettings Default => new();
}
