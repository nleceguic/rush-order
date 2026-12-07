namespace RushOrder.Infrastructure.Settings;

public sealed class JwtSettings
{
    public string Issuer { get; set; } = "RushOrder";
    public string Audience { get; set; } = "RushOrder.API";
    public string CustomerAudience { get; set; } = "RushOrder.Customers";
    public int AccessTokenExpirationMinutes { get; set; } = 15;
    public int RefreshTokenExpirationDays { get; set; } = 30;

    // Short on purpose: the PWA renews the session silently while the table's QR code is still
    // valid, so the lifetime only bounds how long a copied token stays usable.
    public int QrSessionTokenExpirationMinutes { get; set; } = 30;

    public string PrivateKeyPath { get; set; } = "keys/private.pem";
    public string PublicKeyPath { get; set; } = "keys/public.pem";
}
