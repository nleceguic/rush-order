namespace RushOrder.Desktop.Core.Auth;

public sealed record AuthUserDto(Guid Id, string Email, string Role, IReadOnlyList<Guid>? Restaurants);

/// <summary>Body of <c>POST auth/login</c>: either tokens, or a temporary token for the MFA step.</summary>
public sealed record LoginResponse(
    bool RequiresMfa,
    string? TempToken,
    string? AccessToken,
    string? RefreshToken,
    DateTimeOffset? ExpiresAt,
    AuthUserDto? User);

public sealed record TokenResponse(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);

public sealed record RestaurantDto(Guid Id, string Name, string? LogoUrl, string Currency, string Timezone);
