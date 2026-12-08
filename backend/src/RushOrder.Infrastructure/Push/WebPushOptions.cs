namespace RushOrder.Infrastructure.Push;

/// <summary>
/// VAPID keys for web push, generated once per deployment (for instance with
/// <c>npx web-push generate-vapid-keys</c>). Without them the API turns the feature off and
/// says so, instead of accepting subscriptions it could never use.
/// </summary>
public sealed class WebPushOptions
{
    public const string Section = "WebPush";

    /// <summary>A mailto: or https: contact for the push services, required by VAPID.</summary>
    public string Subject { get; set; } = string.Empty;

    public string PublicKey { get; set; } = string.Empty;
    public string PrivateKey { get; set; } = string.Empty;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Subject)
        && !string.IsNullOrWhiteSpace(PublicKey)
        && !string.IsNullOrWhiteSpace(PrivateKey);
}
