using RushOrder.Domain.Entities;

namespace RushOrder.Application.Customers.Accounts;

// Field names match the customer app's AuthUser, which it stores as the signed-in user.
public record CustomerProfileDto(
    Guid Id,
    string Email,
    string FullName,
    int LoyaltyPoints,
    string LoyaltyLevel,
    string? Phone,
    IReadOnlyList<string> DietaryPrefs,
    IReadOnlyList<Guid> FavoriteRestaurantIds,
    bool NotifyOrderReady,
    bool NotifyPromotions)
{
    public static CustomerProfileDto From(Customer customer) => new(
        customer.Id,
        customer.Email?.Value ?? string.Empty,
        customer.DisplayName,
        customer.LoyaltyPoints,
        customer.LoyaltyLevel.ToString(),
        customer.Phone,
        customer.Preferences.DietaryRestrictions,
        [],
        customer.Preferences.PushNotificationsEnabled,
        customer.Preferences.MarketingOptIn);
}

public record CustomerAuthResult(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiry,
    CustomerProfileDto User);

public record CustomerTokenPair(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiry);
