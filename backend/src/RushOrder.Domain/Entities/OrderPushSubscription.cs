using RushOrder.Domain.Common;

namespace RushOrder.Domain.Entities;

/// <summary>
/// A browser that asked to be told when one order is ready. It is only good for that order:
/// once the notification goes out the subscription is dropped, and a guest who wants to hear
/// about the next round turns the switch on again for it.
/// </summary>
public sealed class OrderPushSubscription : TenantEntity
{
    public const int MaxEndpointLength = 1000;
    public const int MaxKeyLength = 200;

    public static readonly IReadOnlyList<string> Languages = ["es", "ca", "en", "fr"];

    public Guid OrderId { get; private set; }

    /// <summary>The push service URL the browser gave us; it identifies the device.</summary>
    public string Endpoint { get; private set; } = string.Empty;

    public string P256dh { get; private set; } = string.Empty;
    public string Auth { get; private set; } = string.Empty;

    /// <summary>The language the guest reads the app in, so the notification reads the same.</summary>
    public string Language { get; private set; } = "es";

    private OrderPushSubscription() { } // EF Core

    private OrderPushSubscription(
        Guid tenantId, Guid orderId, string endpoint, string p256dh, string auth, string language) : base(tenantId)
    {
        if (orderId == Guid.Empty)
            throw new ArgumentException("OrderId cannot be empty.", nameof(orderId));

        OrderId = orderId;
        SetKeys(endpoint, p256dh, auth, language);
    }

    public static OrderPushSubscription Create(
        Guid tenantId, Guid orderId, string endpoint, string p256dh, string auth, string language)
        => new(tenantId, orderId, endpoint, p256dh, auth, language);

    /// <summary>Browsers rotate keys for the same endpoint; the latest ones win.</summary>
    public void Renew(string p256dh, string auth, string language) => SetKeys(Endpoint, p256dh, auth, language);

    private void SetKeys(string endpoint, string p256dh, string auth, string language)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("The push endpoint must be an absolute https URL.", nameof(endpoint));
        if (endpoint.Length > MaxEndpointLength)
            throw new ArgumentException("The push endpoint is too long.", nameof(endpoint));
        if (string.IsNullOrWhiteSpace(p256dh) || p256dh.Length > MaxKeyLength)
            throw new ArgumentException("The p256dh key is missing or too long.", nameof(p256dh));
        if (string.IsNullOrWhiteSpace(auth) || auth.Length > MaxKeyLength)
            throw new ArgumentException("The auth secret is missing or too long.", nameof(auth));

        Endpoint = endpoint;
        P256dh = p256dh;
        Auth = auth;
        Language = Languages.Contains(language) ? language : "es";
    }
}
