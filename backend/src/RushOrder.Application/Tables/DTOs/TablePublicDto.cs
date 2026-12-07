namespace RushOrder.Application.Tables.DTOs;

public record TablePublicDto(
    Guid TableId,
    string Name,
    int Capacity,
    string? Zone,
    Guid RestaurantId,
    string RestaurantName,
    string Currency,
    string? LogoUrl,
    string? CoverImageUrl,
    bool UpsellingEnabled,
    IReadOnlyList<string> AvailableLocales,
    decimal VatRate,
    bool OnlinePaymentEnabled,
    string? WelcomeMessage,
    string? Description,
    // The PWA works out whether the kitchen is open on the guest's clock, so it gets the
    // restaurant's IANA time zone and the kitchen hours as local HH:mm.
    string Timezone,
    string KitchenOpensAt,
    string KitchenClosesAt,
    string SessionToken,
    DateTimeOffset SessionExpiresAt);
